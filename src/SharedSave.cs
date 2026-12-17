using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace AviassemblyMultiplayer
{
    /// <summary>
    /// One player shares the save they have open. Others load a copy of it, and from then on every change goes
    /// through the sharing player, so all copies see the same changes exactly once.
    /// </summary>
    public class SharedSave
    {
        public enum Role { None, Host, Loading, Guest }

        const string FilePrefix = "Shared - ";
        const float CollectInterval = 0.25f, OfferInterval = 2f, OfferLifetime = 7f, LoadTimeout = 90f;
        const int MaxSaveBytes = 16 * 1024 * 1024;
        const int MaxPacketBytes = 1000 * 1000; // Steam's limit for one reliable packet is 1 MiB
        const int GameModeOffset = 8; // after the version number and the play time

        readonly Action<ulong, byte[], bool> send;
        readonly Func<IEnumerable<ulong>> peers;
        readonly Func<ulong, string> nameOf;
        readonly Action<string> toast;
        readonly Func<ulong> hostOfLobby;

        readonly Progress progress = new Progress();
        readonly HashSet<ulong> guests = new HashSet<ulong>();
        readonly HashSet<ulong> waiting = new HashSet<ulong>();
        readonly Dictionary<ulong, (int share, float seen)> offers = new Dictionary<ulong, (int, float)>();
        readonly Queue<byte[]> incoming = new Queue<byte[]>();
        // Missions, scrap and fires only exist while flying, so changes to them wait for the next flight.
        readonly List<(string who, ProgressChange change)> held = new List<(string, ProgressChange)>();
        int share;
        ulong host;
        string file;
        MoneyManager game; // replaced whenever a save is loaded
        float nextCollect, nextOffer, loadStarted;

        public Role State { get; private set; }

        // The lobby: everyone at the title screen sees the save the host chose, and goes in when the host starts.
        readonly Dictionary<ulong, (bool atTitle, float seen)> where = new Dictionary<ulong, (bool, float)>();
        float nextLobby, loadRequested;
        bool startWhenLoaded;
        float startRequested = -1f;
        /// <summary>The save the lobby will play: chosen here by the host, or as the host told us.</summary>
        public string Chosen { get; private set; }
        /// <summary>The host has pressed Start and is loading.</summary>
        public bool Starting { get; private set; }
        public bool AtTitle(ulong peer) => where.TryGetValue(peer, out var w) && w.atTitle && Time.unscaledTime - w.seen < 5f;
        static bool OnTitleScreen => Game != null && Game.inMenu && !Game.Loading;

        public void Choose(string save) { Chosen = save; nextLobby = 0f; }

        /// <summary>The saves to choose from, newest first. Copies made by joining a shared save are left out.</summary>
        static List<(string name, DateTime time)> recent;
        static float recentRead = -10f;

        public static List<(string name, DateTime time)> RecentSaves()
        {
            // Read from disk once a second at most: the window asks every frame.
            if (recent != null && Time.unscaledTime - recentRead < 1f) return recent;
            recentRead = Time.unscaledTime;
            return recent = ReadSaves();
        }

        static List<(string name, DateTime time)> ReadSaves()
        {
            var folder = Path.Combine(Application.persistentDataPath, "SaveGames");
            if (!Directory.Exists(folder)) return new List<(string, DateTime)>();
            return new DirectoryInfo(folder).GetFiles("*.plane").OrderByDescending(f => f.LastWriteTimeUtc)
                .Select(f => (Path.GetFileNameWithoutExtension(f.Name), f.LastWriteTimeUtc)).Where(n => !n.Item1.StartsWith(FilePrefix)).Take(6).ToList();
        }

        /// <summary>Host: loads the chosen save into the hangar and shares it as soon as it is open.</summary>
        public void Start()
        {
            if (State != Role.None || Chosen == null) return;
            // The title screen can still be settling for a moment, so keep trying for a while.
            startRequested = Time.unscaledTime;
            Starting = true;
            nextLobby = 0f;
        }

        void Begin()
        {
            var g = Game;
            // The host carries on where the save left off: flying from an airport, or in the hangar.
            if (!File.Exists(Path.Combine(Application.persistentDataPath, "SaveGames", Chosen + ".plane")))
            { toast("That save could not be found"); Starting = false; return; }
            g.currentSaveFile = Chosen;
            Starting = startWhenLoaded = true;
            loadRequested = Time.unscaledTime;
            nextLobby = 0f;
            g.StartGame();
        }

        public SharedSave(Action<ulong, byte[], bool> send, Func<IEnumerable<ulong>> peers, Func<ulong, string> nameOf, Action<string> toast, Func<ulong> hostOfLobby)
        {
            this.send = send; this.peers = peers; this.nameOf = nameOf; this.toast = toast; this.hostOfLobby = hostOfLobby;
        }

        static GameManager Game => Singleton<GameManager>.Instance;
        static bool InGame => Game != null && !Game.inMenu && !Game.Loading && Singleton<MoneyManager>.Instance != null;

        static bool Crashed => GameManager.gameMode == GameMode.Flying && Singleton<PlaneContainer>.Instance.GetComponent<PlaneController>().Exploded;

        public bool CanShare => State == Role.None && InGame;
        public bool CanJoin => State == Role.None && Offer != 0 && Game != null && Game.inMenu && !Game.Loading;
        /// <summary>A player who is sharing their save, or 0.</summary>
        public ulong Offer => offers.Keys.FirstOrDefault();
        public string Partner => nameOf(State == Role.None ? Offer : host);
        public int Guests => guests.Count;
        public bool Shares(ulong peer) => guests.Contains(peer) || (State == Role.Guest && peer == host);

        public void Share()
        {
            if (!CanShare) return;
            State = Role.Host;
            share = UnityEngine.Random.Range(1, int.MaxValue);
            game = Singleton<MoneyManager>.Instance;
            nextOffer = 0f;
            progress.Rebase();
            Earnings.Clear();
        }

        public void Join()
        {
            if (!CanJoin) return;
            host = Offer;
            share = offers[host].share;
            file = null;
            incoming.Clear();
            State = Role.Loading;
            loadStarted = Time.unscaledTime;
            send(host, Message(MessageType.RequestSave), true);
        }

        /// <summary>Stops sharing. Everyone keeps their own copy as it is.</summary>
        public void Stop()
        {
            if (State == Role.None) return;
            if ((State == Role.Host || State == Role.Guest) && InGame && Singleton<MoneyManager>.Instance == game) SendChanges();
            foreach (var peer in State == Role.Host ? peers().ToList() : new List<ulong> { host }) send(peer, Message(MessageType.StopSharing), true);
            Reset();
        }

        void Reset()
        {
            State = Role.None;
            guests.Clear();
            waiting.Clear();
            incoming.Clear();
            held.Clear();
            game = null;
            host = 0;
        }

        public void PeerLeft(ulong peer, string name)
        {
            guests.Remove(peer);
            waiting.Remove(peer);
            offers.Remove(peer);
            where.Remove(peer);
            if (peer == host && State != Role.None) HostStopped(name);
        }

        void HostStopped(string name)
        {
            toast(State == Role.Guest ? name + " stopped sharing. You can play on in your copy." : name + " stopped sharing");
            Reset();
        }

        public void Tick()
        {
            float now = Time.unscaledTime;
            foreach (var old in offers.Where(o => now - o.Value.seen > OfferLifetime).Select(o => o.Key).ToList()) offers.Remove(old);
            if (now >= nextLobby)
            {
                nextLobby = now + 1f;
                bool title = OnTitleScreen;
                foreach (var peer in peers()) send(peer, Message(MessageType.Lobby, w => { w.Write(title); w.Write(Chosen ?? ""); w.Write(Starting); }), true);
            }
            if (State == Role.None)
            {
                if (startRequested >= 0f)
                {
                    if (OnTitleScreen && Chosen != null) { startRequested = -1f; Begin(); }
                    else if (now - startRequested > 10f) { startRequested = -1f; Starting = false; toast("The game could not be started. Try again."); }
                }
                if (startWhenLoaded && CanShare) { startWhenLoaded = false; Share(); }
                else if (startWhenLoaded && OnTitleScreen && now - loadRequested > 60f) { startWhenLoaded = false; Starting = false; }
                // Friends at the title screen go in the moment a save is shared.
                if (CanJoin) Join();
                return;
            }
            Starting = false;

            if (State == Role.Loading)
            {
                if (now - loadStarted > LoadTimeout) { toast("The shared save did not load"); Stop(); }
                else if (game != null && InGame)
                {
                    State = Role.Guest;
                    toast("You joined " + nameOf(host) + "'s game");
                    RestorePlane();
                }
                return;
            }

            // Back at the title screen, or another save was loaded.
            if (game == null || Singleton<MoneyManager>.Instance != game) { Stop(); return; }
            if (State == Role.Host && now >= nextOffer)
            {
                nextOffer = now + OfferInterval;
                foreach (var peer in peers()) send(peer, Message(MessageType.OfferSave, w => w.Write(Application.version)), true);
            }
            if (Game.Loading) return;
            while (incoming.Count > 0) Receive(incoming.Dequeue());
            if (State == Role.Guest) KeepPlane();
            if (held.Count > 0 && LocalPlane.Flying)
            {
                SendChanges();
                foreach (var (who, later) in held.ToList()) progress.Apply(later, what => toast(who + " " + what));
                held.Clear();
            }
            if (now < nextCollect) return;
            nextCollect = now + CollectInterval;
            SendChanges();
            if (waiting.Count > 0 && !Crashed) SendSave();
        }

        // A guest's copy of the save holds the host's plane. Each guest's own plane is kept here between games.
        const int PlaneVersion = 31; // the game's current plane format
        byte[] keptPlane;
        float nextKeep;
        string PlaneFile => Path.Combine(Application.persistentDataPath, "AviassemblyMultiplayer", "plane-" + host + ".bin");

        void KeepPlane()
        {
            if (GameManager.gameMode != GameMode.Building || Time.unscaledTime < nextKeep) return;
            nextKeep = Time.unscaledTime + 2f;
            var storage = Singleton<PlaneStorage>.Instance;
            if (storage == null) return;
            var bytes = storage.SaveToStream().ToArray();
            if (keptPlane != null && bytes.SequenceEqual(keptPlane)) return;
            keptPlane = bytes;
            Directory.CreateDirectory(Path.GetDirectoryName(PlaneFile));
            File.WriteAllBytes(PlaneFile, bytes);
        }

        void RestorePlane()
        {
            keptPlane = null;
            var storage = Singleton<PlaneStorage>.Instance;
            if (!File.Exists(PlaneFile) || storage == null || GameManager.gameMode != GameMode.Building) return;
            try
            {
                var bytes = File.ReadAllBytes(PlaneFile);
                storage.LoadFromStream(new MemoryStream(bytes), PlaneVersion);
                Singleton<BuildingCamera>.Instance?.UpdateOrigin(true);
                keptPlane = bytes;
                Plugin.Log.LogInfo("Put back your own plane");
            }
            catch (Exception e) { Plugin.Log.LogWarning("Could not put back your plane: " + e.Message); }
        }

        void SendChanges()
        {
            var change = progress.Collect();
            if (change.Empty) return;
            var data = Message(MessageType.Change, w => { w.Write(0UL); change.Write(w); });
            if (State == Role.Guest) send(host, data, true);
            else foreach (var guest in guests) send(guest, data, true);
        }

        // Runs right after SendChanges, so the save holds exactly what the other guests have been told.
        void SendSave()
        {
            var joining = waiting.ToList();
            waiting.Clear();
            byte[] packet;
            var storage = Singleton<PersistentStorage>.Instance;
            // One folder above the saves, so it never shows up in the game's list.
            var name = Path.Combine("..", "AviassemblyMultiplayer");
            var path = Path.Combine(storage.SaveFilePath, name + ".plane");
            try
            {
                storage.Save(name);
                var bytes = File.ReadAllBytes(path);
                packet = Message(MessageType.Save, w => { using var gz = new GZipStream(w.BaseStream, System.IO.Compression.CompressionLevel.Optimal, true); gz.Write(bytes, 0, bytes.Length); });
            }
            finally { File.Delete(path); }
            foreach (var guest in joining)
            {
                if (packet.Length > MaxPacketBytes) { toast("This save is too large to share"); break; }
                send(guest, packet, true);
                guests.Add(guest);
                toast(nameOf(guest) + " is joining your save");
            }
            Plugin.Log.LogInfo($"Sent the save: {packet.Length} bytes");
        }

        public void Handle(ulong from, byte[] data)
        {
            var type = (MessageType)data[0];
            using var r = Reader(data, out int id);
            switch (type)
            {
                case MessageType.OfferSave:
                    if (r.ReadString() != Application.version) return; // saves differ between game versions
                    if (!offers.ContainsKey(from) && State == Role.None) toast(nameOf(from) + " is sharing their save");
                    offers[from] = (id, Time.unscaledTime);
                    break;
                case MessageType.Lobby:
                    bool title = r.ReadBoolean();
                    var chosen = r.ReadString();
                    bool starting = r.ReadBoolean();
                    where[from] = (title, Time.unscaledTime);
                    // Only the host's choice counts.
                    if (from == hostOfLobby())
                    {
                        Chosen = chosen.Length > 0 ? chosen : null;
                        Starting = starting;
                    }
                    break;
                case MessageType.RequestSave:
                    if (State != Role.Host || id != share) return;
                    guests.Remove(from);
                    waiting.Add(from);
                    break;
                case MessageType.StopSharing:
                    offers.Remove(from);
                    guests.Remove(from);
                    waiting.Remove(from);
                    if (from == host && id == share && State != Role.None) HostStopped(nameOf(from));
                    break;
                case MessageType.Save:
                    if (State == Role.Loading && file == null && from == host && id == share) Load(data);
                    break;
                case MessageType.Change:
                    if (id != share) return;
                    if (State == Role.Host && guests.Contains(from))
                    {
                        // Names the sender itself, so a guest cannot speak for someone else.
                        r.ReadUInt64();
                        var change = ProgressChange.Read(r);
                        var relay = Message(MessageType.Change, w => { w.Write(from); change.Write(w); });
                        incoming.Enqueue(relay);
                    }
                    else if (from == host && (State == Role.Loading || State == Role.Guest)) incoming.Enqueue(data);
                    break;
            }
        }

        void Receive(byte[] data)
        {
            using var r = Reader(data, out _);
            ulong origin = r.ReadUInt64();
            var change = ProgressChange.Read(r);
            SendChanges();
            if (State == Role.Host) foreach (var guest in guests) if (guest != origin) send(guest, data, true);
            var who = nameOf(origin == 0 ? host : origin);
            if (LocalPlane.Flying) { progress.Apply(change, what => toast(who + " " + what)); return; }
            // Editing the plane in the hangar: take what is safe now, keep the rest for the next flight.
            var (safe, later) = change.Split();
            progress.Apply(safe, what => toast(who + " " + what));
            if (!later.Empty) held.Add((who, later));
        }

        void Load(byte[] packet)
        {
            var game = Game;
            if (game == null || !game.inMenu || game.Loading) { toast("Go to the title screen to join a shared save"); Stop(); return; }
            var bytes = Protocol.Unzip(packet, 5, MaxSaveBytes);
            // Start in the hangar, not wherever the other player's plane is.
            BitConverter.GetBytes((int)GameMode.Building).CopyTo(bytes, GameModeOffset);

            file = FilePrefix + FileName(nameOf(host));
            PersistentStorage.CreateSaveFolder();
            var path = Path.Combine(Application.persistentDataPath, "SaveGames", file + ".plane");
            if (File.Exists(path)) File.Copy(path, path + ".bak", true);
            File.WriteAllBytes(path, bytes);
            game.currentSaveFile = file;
            // Added only now, so that it runs after the game's own handler, which reads the save.
            SceneManager.sceneLoaded += OnSceneLoaded;
            game.StartGame();
            Plugin.Log.LogInfo($"Loading the shared save: {bytes.Length} bytes");
        }

        static string FileName(string player)
        {
            var name = new string(player.Where(c => char.IsLetterOrDigit(c) || c == ' ' || c == '-' || c == '_').Take(32).ToArray()).Trim();
            return name.Length > 0 ? name : "friend";
        }

        void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            if (scene.name != "Game") return;
            SceneManager.sceneLoaded -= OnSceneLoaded;
            if (Game.currentSaveFile != file) return;
            // The save carries the other player's autosave name, which could be the name of one of ours.
            Singleton<PersistentStorage>.Instance.autoSave.SetAutoSaveName();
            if (State != Role.Loading) return;
            game = Singleton<MoneyManager>.Instance;
            progress.Rebase();
            Earnings.Clear();
        }

        byte[] Message(MessageType type, Action<BinaryWriter> write = null)
        {
            using var ms = new MemoryStream();
            using var w = new BinaryWriter(ms);
            w.Write((byte)type);
            w.Write(share);
            write?.Invoke(w);
            w.Flush();
            return ms.ToArray();
        }

        static BinaryReader Reader(byte[] data, out int share)
        {
            var r = new BinaryReader(new MemoryStream(data, 1, data.Length - 1));
            share = r.ReadInt32();
            return r;
        }
    }
}
