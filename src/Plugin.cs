using System;
using System.Collections.Generic;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using UnityEngine;

namespace AviassemblyMultiplayer
{
    [BepInPlugin("aviassembly.multiplayer", "Aviassembly Multiplayer", Version)]
    public class Plugin : BaseUnityPlugin
    {
        public static ManualLogSource Log;

        public const string Version = "0.6.0";

        void Awake()
        {
            Log = Logger;
            var menuKey = Config.Bind("General", "MenuKey", KeyCode.F8, "Opens the multiplayer window.");
            var echo = Config.Bind("Debug", "Echo", false, "Shows a copy of your own plane beside you, to test without a second player.");
            var update = Config.Bind("General", "AutoUpdate", true, "Checks for a new version of this mod when the game starts and offers to install it.");
            // A separate object, because the game's scene changes can take the plugin's own one down.
            var host = new GameObject("AviassemblyMultiplayer") { hideFlags = HideFlags.HideAndDontSave };
            DontDestroyOnLoad(host);
            Earnings.Patch();
            host.AddComponent<Multiplayer>().Init(menuKey, echo, update);
            Log.LogInfo("Loaded. Press " + menuKey.Value + " for the multiplayer window.");
        }
    }

    public class Multiplayer : MonoBehaviour
    {
        const float SendInterval = 1f / 20f;
        const ulong EchoPeer = 1;

        readonly SteamSession steam = new SteamSession();
        readonly LocalPlane local = new LocalPlane();
        readonly Dictionary<ulong, RemotePlane> remotes = new Dictionary<ulong, RemotePlane>();
        readonly Dictionary<ulong, WorkshopView> workshops = new Dictionary<ulong, WorkshopView>();
        readonly Dictionary<ulong, float> lastRequest = new Dictionary<ulong, float>();
        readonly Dictionary<ulong, float> lastPlaneSent = new Dictionary<ulong, float>();
        readonly Queue<byte[]> echoQueue = new Queue<byte[]>();
        ConfigEntry<KeyCode> menuKey;
        ConfigEntry<bool> echo;
        float nextSend, nextRefresh, nextError, lastError;
        GameUI ui;
        SharedSave shared;

        public SteamSession Steam => steam;
        public void DownloadUpdate(string version, Action<bool> done) => StartCoroutine(AutoUpdate.Download(version, done));
        public SharedSave Shared => shared;
        public string MenuKey => menuKey.Value.ToString();
        public bool Echo { get => echo.Value; set => echo.Value = value; }
        /// <summary>True for a while after something inside the mod failed.</summary>
        public bool Faulted => lastError > 0f && Time.unscaledTime - lastError < 10f;

        public void Init(ConfigEntry<KeyCode> key, ConfigEntry<bool> echoMode, ConfigEntry<bool> autoUpdate)
        {
            menuKey = key;
            echo = echoMode;
            GameManager.flyModeLoaded += local.Reset;
            ui = new GameUI(this);
            shared = new SharedSave(Send, () => steam.Peers.Keys, NameOf, ui.Toast, () => steam.HostId);
            steam.PeerLeft += (id, name) => { Remove(id); ui.Toast(name + " left"); shared.PeerLeft(id, name); };
            steam.Leaving += shared.Stop;
            if (autoUpdate.Value) StartCoroutine(AutoUpdate.Check(Plugin.Version, ui.OfferUpdate));
            steam.PeerJoined += name => ui.Toast(name + " joined");
        }

        IEnumerable<ulong> Peers()
        {
            foreach (var id in steam.Peers.Keys) yield return id;
            if (echo.Value) yield return EchoPeer;
        }

        string NameOf(ulong id) => id == EchoPeer ? "Your copy" : steam.Peers.TryGetValue(id, out var n) ? n : "?";

        void Update()
        {
            Guard(Network);
            Guard(UpdateUI);
        }

        void Network()
        {
            steam.Hook();
            if (Time.unscaledTime >= nextRefresh)
            {
                nextRefresh = Time.unscaledTime + 1f;
                steam.RefreshPeers();
                if (!echo.Value) Remove(EchoPeer);
            }
            steam.Receive(Handle);
            shared.Tick();
            for (int n = echoQueue.Count; n > 0; n--) Handle(EchoPeer, echoQueue.Dequeue());

            var workshop = local.WorkshopTick();
            if (workshop != null) foreach (var peer in Peers()) Send(peer, workshop, true);

            if (Time.unscaledTime < nextSend) return;
            nextSend = Time.unscaledTime + SendInterval;
            var state = local.Tick();
            if (state == null) return;
            foreach (var peer in Peers()) Send(peer, state, false);
        }

        // LateUpdate, so the copies move after the game has moved everything else.
        void LateUpdate() => Guard(() =>
        {
            bool flying = LocalPlane.Flying;
            int world = flying ? LocalPlane.World : 0;
            foreach (var r in remotes.Values) r.Update(flying, world);
            ui.DrawTags();
            ui.DrawMapMarkers();
            (ulong peer, WorkshopView view) shown = default;
            foreach (var pair in workshops)
                if (pair.Value.HasPlane && (shown.view == null || pair.Value.Updated > shown.view.Updated)) shown = (pair.Key, pair.Value);
            shown.view?.Draw();
            ui.DrawWorkshop(shown.view == null ? null : NameOf(shown.peer), shown.view);
        });

        void Guard(Action action)
        {
            try { action(); }
            catch (Exception e)
            {
                lastError = Time.unscaledTime;
                if (Time.unscaledTime < nextError) return;
                nextError = Time.unscaledTime + 5f;
                Plugin.Log.LogError(e);
            }
        }

        void Send(ulong peer, byte[] data, bool reliable)
        {
            if (peer == EchoPeer) echoQueue.Enqueue(data);
            else steam.Send(peer, data, reliable);
        }

        void Handle(ulong from, byte[] data)
        {
            if (data == null || data.Length == 0) return;
            try
            {
                switch ((MessageType)data[0])
                {
                    case MessageType.RequestPlane:
                        if (local.PlaneMessage == null || Recently(lastPlaneSent, from, 1f)) return;
                        Send(from, local.PlaneMessage, true);
                        break;
                    case MessageType.Plane:
                        var parts = Protocol.ReadPlane(data, out int id);
                        Remote(from).Build(id, parts);
                        Plugin.Log.LogInfo($"Built {NameOf(from)}'s plane: {parts.Count} parts");
                        break;
                    case MessageType.Workshop:
                        var built = Protocol.ReadPlane(data, out _);
                        // Part models only exist once a game is loaded; the plane is sent again every few seconds.
                        if (!InGame && built.Count > 0) return;
                        if (!workshops.TryGetValue(from, out var view)) workshops[from] = view = new WorkshopView();
                        view.Show(built);
                        break;
                    case MessageType.State:
                        var state = Protocol.ReadState(data, data.Length);
                        var remote = Remote(from);
                        remote.AddState(state);
                        // Part prefabs only exist once a game is loaded, so ask when we are flying too.
                        if (remote.Needs(state.PlaneId) && InGame && !Recently(lastRequest, from, 2f))
                            Send(from, Protocol.RequestPlane(), true);
                        break;
                    default:
                        shared.Handle(from, data);
                        break;
                }
            }
            catch (Exception e) { Plugin.Log.LogWarning($"Bad packet from {NameOf(from)}: {e}"); }
        }

        static bool InGame
        {
            get { var g = Singleton<GameManager>.Instance; return g != null && !g.inMenu && !g.Loading; }
        }

        static bool Recently(Dictionary<ulong, float> times, ulong id, float seconds)
        {
            if (times.TryGetValue(id, out var t) && Time.unscaledTime - t < seconds) return true;
            times[id] = Time.unscaledTime;
            return false;
        }

        RemotePlane Remote(ulong id)
        {
            if (!remotes.TryGetValue(id, out var r))
                remotes[id] = r = new RemotePlane { Offset = id == EchoPeer ? EchoOffset() : Vector3.zero };
            return r;
        }

        // Ahead and to the side, so the chase camera can see it.
        static Vector3 EchoOffset()
        {
            var plane = Singleton<PlaneContainer>.Instance;
            var forward = plane != null && LocalPlane.Flying ? plane.transform.InverseTransformDirection(plane.Forward) : Vector3.forward;
            return forward * 14f + Vector3.Cross(Vector3.up, forward) * 14f;
        }

        void Remove(ulong id)
        {
            if (remotes.TryGetValue(id, out var r)) r.Destroy();
            remotes.Remove(id);
            if (workshops.TryGetValue(id, out var w)) w.Destroy();
            workshops.Remove(id);
            lastRequest.Remove(id);
            lastPlaneSent.Remove(id);
        }

        void OnApplicationQuit() => Guard(steam.Leave);

        void UpdateUI()
        {
            if (Input.GetKeyDown(menuKey.Value)) ui.Toggle();
            ui.Refresh();
        }

        public IEnumerable<(string name, string state)> Players()
        {
            foreach (var peer in Peers()) yield return (NameOf(peer), Describe(peer));
        }

        public IEnumerable<(string name, Vector3 position)> VisiblePlanes()
        {
            foreach (var pair in remotes)
                if (pair.Value.Shown) yield return (NameOf(pair.Key), pair.Value.Position);
        }

        public IEnumerable<(string name, Vector3 position, Vector3 forward)> MapPlanes()
        {
            foreach (var pair in remotes)
                if (pair.Value.OnMap && pair.Value.World == LocalPlane.World) yield return (NameOf(pair.Key), pair.Value.MapPosition, pair.Value.MapForward);
        }

        public static string Distance(float metres) => metres < 1000f ? $"{metres:0} m" : $"{metres / 1000f:0.0} km";

        string Describe(ulong peer)
        {
            string role = peer == steam.HostId ? "host, " : "";
            if (!remotes.TryGetValue(peer, out var r) || !r.Flying) return role + (shared.AtTitle(peer) ? "in the lobby" : "in the game");
            if (!LocalPlane.Flying) return role + "flying";
            if (r.World != LocalPlane.World) return "on a different map";
            if (r.Crashed) return "crashed";
            return r.Shown ? Distance(Vector3.Distance(r.Position, Singleton<PlaneContainer>.Instance.transform.position)) : "loading";
        }
    }
}
