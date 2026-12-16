using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEngine;

namespace AviassemblyMultiplayer
{
    /// <summary>What changed in someone's save since the last time they told the others.</summary>
    public class ProgressChange
    {
        const int MaxItems = 20000;

        public struct Cargo { public string Id, Type; public int Amount; }
        public struct NewQuest { public string Airport, Id; public List<Cargo> Deliveries; }
        public struct QuestChange { public string Airport, Id; public bool Completed; public int Amount; public float Reward; }
        public struct AirportChange { public string Airport, Quest; public bool Accepted; }

        /// <summary>Money earned. Spending is not sent, so everyone has their own budget but earns what anyone earns.</summary>
        public float Earned;
        public int Scrap, AdvancedScrap;
        public List<string> Parts = new List<string>();
        public List<Vector2Int> Cells = new List<Vector2Int>();
        public List<NewQuest> NewQuests = new List<NewQuest>();
        public List<QuestChange> Quests = new List<QuestChange>();
        public List<AirportChange> Airports = new List<AirportChange>();
        public List<(string continent, int count)> ScrapTaken = new List<(string, int)>();
        public List<int> FiresOut = new List<int>();

        public bool Empty => Earned == 0f && Scrap == 0 && AdvancedScrap == 0 && Parts.Count + Cells.Count + NewQuests.Count
            + Quests.Count + Airports.Count + ScrapTaken.Count + FiresOut.Count == 0;

        /// <summary>The part that is safe to apply anywhere, and the part that needs the flight scene.</summary>
        public (ProgressChange now, ProgressChange later) Split()
        {
            var now = new ProgressChange { Earned = Earned, Scrap = Scrap, AdvancedScrap = AdvancedScrap, Parts = Parts, Cells = Cells };
            var later = new ProgressChange { NewQuests = NewQuests, Quests = Quests, Airports = Airports, ScrapTaken = ScrapTaken, FiresOut = FiresOut };
            return (now, later);
        }

        public void Write(BinaryWriter w)
        {
            w.Write(Earned); w.Write(Scrap); w.Write(AdvancedScrap);
            WriteList(w, Parts, w.Write);
            WriteList(w, Cells, c => { w.Write(c.x); w.Write(c.y); });
            WriteList(w, NewQuests, q =>
            {
                w.Write(q.Airport); w.Write(q.Id);
                WriteList(w, q.Deliveries, d => { w.Write(d.Id); w.Write(d.Type); w.Write(d.Amount); });
            });
            WriteList(w, Quests, q => { w.Write(q.Airport); w.Write(q.Id); w.Write(q.Completed); w.Write(q.Amount); w.Write(q.Reward); });
            WriteList(w, Airports, a => { w.Write(a.Airport); w.Write(a.Quest); w.Write(a.Accepted); });
            WriteList(w, ScrapTaken, s => { w.Write(s.continent); w.Write(s.count); });
            WriteList(w, FiresOut, w.Write);
        }

        public static ProgressChange Read(BinaryReader r) => new ProgressChange
        {
            Earned = Protocol.ReadFloat(r), Scrap = r.ReadInt32(), AdvancedScrap = r.ReadInt32(),
            Parts = ReadList(r, r.ReadString),
            Cells = ReadList(r, () => new Vector2Int(r.ReadInt32(), r.ReadInt32())),
            NewQuests = ReadList(r, () => new NewQuest
            {
                Airport = r.ReadString(), Id = r.ReadString(),
                Deliveries = ReadList(r, () => new Cargo { Id = r.ReadString(), Type = r.ReadString(), Amount = r.ReadInt32() })
            }),
            Quests = ReadList(r, () => new QuestChange
            {
                Airport = r.ReadString(), Id = r.ReadString(), Completed = r.ReadBoolean(), Amount = r.ReadInt32(), Reward = Protocol.ReadFloat(r)
            }),
            Airports = ReadList(r, () => new AirportChange { Airport = r.ReadString(), Quest = r.ReadString(), Accepted = r.ReadBoolean() }),
            ScrapTaken = ReadList(r, () => (r.ReadString(), r.ReadInt32())),
            FiresOut = ReadList(r, r.ReadInt32)
        };

        static void WriteList<T>(BinaryWriter w, List<T> list, Action<T> write)
        {
            w.Write(list.Count);
            foreach (var item in list) write(item);
        }

        static List<T> ReadList<T>(BinaryReader r, Func<T> read)
        {
            int count = r.ReadInt32();
            if (count < 0 || count > MaxItems) throw new InvalidDataException("bad list length " + count);
            var list = new List<T>();
            for (int i = 0; i < count; i++) list.Add(read());
            return list;
        }
    }

    /// <summary>Finds and applies changes to the loaded save. Numbers travel as differences, so two players can earn at once.</summary>
    public class Progress
    {
        struct QuestState { public bool Completed; public int Amount; public float Reward; }

        float lastMoney, earned;
        int scrap, advancedScrap, parts, generated;
        HashSet<Vector2Int> knownCells = new HashSet<Vector2Int>();
        // Map cells from others that arrived while the map was not loaded.
        readonly HashSet<Vector2Int> pendingCells = new HashSet<Vector2Int>();
        List<Vector2Int> flushedInto;
        int flushedCount;
        readonly Dictionary<Quest, QuestState> quests = new Dictionary<Quest, QuestState>();
        readonly Dictionary<Airport, (Quest quest, bool accepted)> airports = new Dictionary<Airport, (Quest, bool)>();
        Dictionary<string, int> scrapTaken = new Dictionary<string, int>();
        HashSet<int> firesOut = new HashSet<int>();

        static ResearchManager Research => Singleton<ResearchManager>.Instance;
        static List<Vector2Int> Discovered => Get<List<Vector2Int>>(Singleton<FogOfWar>.Instance, "discoveredPartitions");
        static List<ContainerQuest> Generated => Get<List<ContainerQuest>>(Singleton<QuestGenerator>.Instance, "generatedQuests");
        static Dictionary<ContinentData, int> Taken => Get<Dictionary<ContinentData, int>>(Singleton<ScrapSpawner>.Instance, "collectedScrapAmount");
        static Fire[] Fires => Get<Fire[]>(Singleton<FireManager>.Instance, "fires");
        // Sandbox airports have no id and no missions.
        static IEnumerable<Airport> Airports => Singleton<AirportManager>.Instance.airports.Where(a => !string.IsNullOrEmpty(a.id));

        const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
        static T Get<T>(object o, string field) => o == null ? default : (T)o.GetType().GetField(field, Private).GetValue(o);
        static object Call(object o, string method, params object[] args) => o.GetType().GetMethod(method, Private).Invoke(o, args);

        /// <summary>Takes the save as it is now as the point to measure changes from.</summary>
        public void Rebase()
        {
            lastMoney = Singleton<MoneyManager>.Instance.money;
            earned = 0f;
            scrap = Research.researchPoints;
            advancedScrap = Research.advancedResearchPoints;
            parts = Research.unlockedParts.Count;
            // A manager that is not loaded right now (the hangar has no flight scene) keeps its old baseline.
            var seen = Discovered;
            if (seen != null) knownCells = new HashSet<Vector2Int>(seen);
            generated = Generated?.Count ?? generated;
            quests.Clear();
            airports.Clear();
            foreach (var a in Airports)
            {
                airports[a] = (a.currentQuest, a.questInitialized);
                foreach (var q in a.allQuests) quests[q] = StateOf(q);
            }
            scrapTaken = TakenByName() ?? scrapTaken;
            firesOut = OutFires() ?? firesOut;
        }

        /// <summary>
        /// Call every frame. Only money gained in flight counts as earned: in the hangar, money goes up when parts
        /// are sold back or an edit is undone, and that is the player's own budget, not income to share.
        /// </summary>
        public void Watch()
        {
            var game = Singleton<GameManager>.Instance;
            float now = Singleton<MoneyManager>.Instance.money;
            if (now > lastMoney && GameManager.gameMode == GameMode.Flying && game != null && !game.Loading && !game.inMenu)
                earned += now - lastMoney;
            lastMoney = now;
        }

        /// <summary>Everything the player changed since the last call.</summary>
        public ProgressChange Collect()
        {
            Watch();
            FlushCells();
            var change = new ProgressChange
            {
                Earned = earned,
                Scrap = Research.researchPoints - scrap,
                AdvancedScrap = Research.advancedResearchPoints - advancedScrap,
                Parts = Research.unlockedParts.Skip(parts).Where(p => p != null).Select(p => p.name).ToList(),
                Cells = Discovered?.Where(c => !knownCells.Contains(c)).ToList() ?? new List<Vector2Int>(),
                FiresOut = OutFires()?.Except(firesOut).ToList() ?? new List<int>()
            };
            foreach (var q in Generated?.Skip(generated) ?? Enumerable.Empty<ContainerQuest>())
                change.NewQuests.Add(new ProgressChange.NewQuest
                {
                    Airport = q.questGiver.id, Id = q.questID,
                    Deliveries = q.childQuests.Cast<DeliveryQuest>().Select(d => new ProgressChange.Cargo { Id = d.questID, Type = d.cargoType.name, Amount = d.amount }).ToList()
                });
            foreach (var a in Airports)
            {
                foreach (var q in a.allQuests)
                {
                    var now = StateOf(q);
                    if (!quests.TryGetValue(q, out var before)) before = now.Completed ? new QuestState { Amount = now.Amount, Reward = now.Reward } : now;
                    if (now.Completed == before.Completed && now.Amount == before.Amount && now.Reward == before.Reward) continue;
                    change.Quests.Add(new ProgressChange.QuestChange
                    {
                        Airport = a.id, Id = q.questID, Completed = now.Completed, Amount = now.Amount - before.Amount, Reward = now.Reward - before.Reward
                    });
                }
                if (!airports.TryGetValue(a, out var was) || was.quest != a.currentQuest || was.accepted != a.questInitialized)
                    change.Airports.Add(new ProgressChange.AirportChange { Airport = a.id, Quest = a.currentQuest?.questID ?? "", Accepted = a.questInitialized });
            }
            foreach (var pair in TakenByName() ?? new Dictionary<string, int>())
            {
                scrapTaken.TryGetValue(pair.Key, out int before);
                if (pair.Value != before) change.ScrapTaken.Add((pair.Key, pair.Value - before));
            }
            if (!change.Empty) Rebase();
            return change;
        }

        /// <summary>Applies another player's changes. Call Collect first, or the player's own unsent ones are lost.</summary>
        public void Apply(ProgressChange change, Action<string> announce)
        {
            Watch();
            try { ApplyAll(change, announce); pendingCells.UnionWith(change.Cells); FlushCells(); }
            finally { Rebase(); } // or a half-applied change would go back out as our own
        }

        static void ApplyAll(ProgressChange change, Action<string> announce)
        {
            Singleton<MoneyManager>.Instance.money += change.Earned;
            Research.researchPoints += change.Scrap;
            Research.advancedResearchPoints += change.AdvancedScrap;

            foreach (var name in change.Parts)
            {
                var part = Research.FindPart(name);
                if (part == null) continue;
                if (Research.unlockedParts.Contains(part))
                {
                    // Both players unlocked it at the same moment and both paid: give one of the payments back.
                    var cost = Research.GetResearchCost(part.gameObject);
                    Research.researchPoints += cost.scrap;
                    Research.advancedResearchPoints += cost.advancedScrap;
                    continue;
                }
                Research.unlockedParts.Add(part);
                announce("unlocked " + (string.IsNullOrEmpty(part.partName) ? part.name : new LocalisedString(part.partName).value));
            }

            foreach (var q in change.NewQuests) AddQuest(q);
            foreach (var q in change.Quests) ApplyQuest(q, announce);
            foreach (var a in change.Airports)
            {
                var airport = Airports.FirstOrDefault(x => x.id == a.Airport);
                var quest = airport?.allQuests.FirstOrDefault(x => x.questID == a.Quest);
                if (quest == null) continue;
                airport.currentQuest = quest;
                airport.questInitialized = a.Accepted;
            }
            // The game only moves on from a finished mission at the moment it is delivered.
            foreach (var a in Airports)
                while (a.currentQuest != null && a.currentQuest.completed && a.currentQuest.followupQuest != null)
                {
                    a.currentQuest = a.currentQuest.followupQuest;
                    a.questInitialized = false;
                }

            foreach (var (continent, count) in change.ScrapTaken) TakeScrap(continent, count);
            var fires = Fires ?? Array.Empty<Fire>();
            foreach (int i in change.FiresOut)
            {
                if (i < 0 || i >= fires.Length || fires[i].health <= 0f) continue;
                typeof(Fire).GetField("reward", Private).SetValue(fires[i], true); // already paid to whoever put it out
                fires[i].Extinguish(fires[i].health);
            }
        }

        /// <summary>Reveals the map cells others found, once the map is loaded.</summary>
        void FlushCells()
        {
            var seen = Discovered;
            // Kept, not cleared: the map is rebuilt for each flight and must get them again if it lost them.
            if (seen == null || pendingCells.Count == 0 || (seen == flushedInto && pendingCells.Count == flushedCount)) return;
            flushedInto = seen; flushedCount = pendingCells.Count;
            var known = new HashSet<Vector2Int>(seen);
            var fresh = pendingCells.Where(known.Add).ToList();
            if (fresh.Count == 0) return;
            seen.AddRange(fresh);
            knownCells.UnionWith(fresh);
            // Redraws the fog texture the map shows; it needs the map to work out where cells go.
            if (Singleton<Map>.Instance != null) Singleton<FogOfWar>.Instance.GetFogOfWarTexture();
            Plugin.Log.LogInfo($"Revealed {fresh.Count} map cells found by others");
        }

        static QuestState StateOf(Quest q) => new QuestState { Completed = q.completed, Amount = (q as DeliveryQuest)?.amount ?? 0, Reward = q.reward };

        static void ApplyQuest(ProgressChange.QuestChange change, Action<string> announce)
        {
            var airport = Airports.FirstOrDefault(a => a.id == change.Airport);
            var quest = airport?.allQuests.FirstOrDefault(q => q.questID == change.Id);
            if (quest == null) return;
            bool finished = change.Completed && !quest.completed;
            quest.completed |= change.Completed;
            quest.reward += change.Reward;
            if (quest is DeliveryQuest delivery)
            {
                delivery.amount += change.Amount;
                Call(delivery, "UpdateText", quest.completed);
            }
            if (finished && airport.currentQuest == quest) announce("finished " + quest.questName);
        }

        static void AddQuest(ProgressChange.NewQuest q)
        {
            var airport = Airports.FirstOrDefault(a => a.id == q.Airport);
            if (airport == null || q.Deliveries.Count > 10 || airport.allQuests.Any(x => x.questID == q.Id)) return;
            var generator = Singleton<QuestGenerator>.Instance;
            var deliveries = new List<DeliveryQuest>();
            foreach (var d in q.Deliveries)
            {
                var cargo = Singleton<AirportManager>.Instance.CargoTypeFromName(d.Type);
                if (cargo == null || d.Amount <= 0) return;
                var delivery = (DeliveryQuest)Call(generator, "CreateDeliveryQuest", cargo, d.Amount, airport);
                delivery.questID = d.Id;
                deliveries.Add(delivery);
            }
            var quest = (ContainerQuest)Call(generator, "CreateContainerQuest", deliveries.ToArray(), airport);
            quest.questID = q.Id;
        }

        static Dictionary<string, int> TakenByName()
        {
            var result = new Dictionary<string, int>();
            foreach (var pair in Taken) result[pair.Key.continentType.name] = pair.Value;
            return result;
        }

        // Scrap lies in different places for everyone, so take away as many pieces as the other player picked up.
        static void TakeScrap(string name, int count)
        {
            var continents = Singleton<ContinentManager>.Instance;
            var continent = continents.continents.FirstOrDefault(c => c.continentType.name == name);
            if (continent == null || count <= 0 || Taken == null) return;
            Taken.TryGetValue(continent, out int before);
            Taken[continent] = before + count;

            var spawner = Singleton<ScrapSpawner>.Instance;
            var pieces = Get<List<GameObject>>(spawner, "scraps");
            var markers = Get<Dictionary<GameObject, HighlightInstance>>(spawner, "scrapHighlighters");
            var plane = Singleton<PlaneContainer>.Instance.transform.position;
            var gone = pieces.Where(p => continents.GetClosestContinent(p.transform.position) == continent)
                .OrderByDescending(p => (p.transform.position - plane).sqrMagnitude).Take(count).ToList();
            foreach (var piece in gone)
            {
                if (markers.TryGetValue(piece, out var marker)) AiportHighlighterManager.RemoveHighlightInstance(marker);
                markers.Remove(piece);
                pieces.Remove(piece);
                UnityEngine.Object.Destroy(piece);
            }
        }

        static HashSet<int> OutFires()
        {
            var result = new HashSet<int>();
            var fires = Fires;
            for (int i = 0; i < fires.Length; i++) if (fires[i].health <= 0f) result.Add(i);
            return result;
        }
    }
}
