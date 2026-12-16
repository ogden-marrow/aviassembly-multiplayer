using System;
using System.Collections.Generic;
using System.Linq;
using Steamworks;
using Steamworks.Data;

namespace AviassemblyMultiplayer
{
    /// <summary>Steam lobby plus peer-to-peer packets between its members.</summary>
    public class SteamSession
    {
        const int Channel = 77; // the game itself sends no P2P packets
        const int MaxPlayers = 8;

        Lobby? lobby;
        bool busy;
        bool hooked;

        public readonly Dictionary<ulong, string> Peers = new Dictionary<ulong, string>();
        public string Status = "Not connected";
        public Lobby? PendingInvite;
        public string PendingInviteFrom;
        ulong pendingSender;
        // Both last until the game is closed.
        readonly HashSet<ulong> muted = new HashSet<ulong>();
        readonly Dictionary<ulong, DateTime> quietUntil = new Dictionary<ulong, DateTime>();

        public event Action<ulong, string> PeerLeft;
        public event Action<string> PeerJoined;
        public event Action Leaving;

        public bool Ready => SteamClient.IsValid;
        public bool Connected => lobby.HasValue;
        /// <summary>True for the player who created the lobby (Steam hands it on if they leave).</summary>
        public bool IsHost => lobby.HasValue && lobby.Value.Owner.Id == SteamClient.SteamId;
        public ulong HostId => lobby.HasValue ? (ulong)lobby.Value.Owner.Id : 0UL;
        public bool Busy => busy;
        public string Code => lobby?.Id.Value.ToString();

        public void Hook()
        {
            if (hooked || !Ready) return;
            hooked = true;
            SteamNetworking.AllowP2PPacketRelay(true);
            SteamNetworking.OnP2PSessionRequest += OnSessionRequest;
            SteamFriends.OnGameLobbyJoinRequested += OnJoinRequested;
            SteamMatchmaking.OnLobbyInvite += OnInvite;
            // Set by Steam when the game is launched by accepting an invite.
            var args = Environment.GetCommandLineArgs();
            int i = Array.IndexOf(args, "+connect_lobby");
            if (i >= 0 && i + 1 < args.Length) Join(args[i + 1]);
        }

        void OnSessionRequest(SteamId id)
        {
            if (IsMember(id)) SteamNetworking.AcceptP2PSessionWithUser(id);
        }

        void OnJoinRequested(Lobby l, SteamId friend) => Join(l.Id);

        void OnInvite(Friend from, Lobby l)
        {
            ulong sender = from.Id;
            var now = DateTime.UtcNow;
            string skipped = muted.Contains(sender) ? "muted"
                : quietUntil.TryGetValue(sender, out var until) && now < until ? "repeat"
                : lobby.HasValue && (ulong)lobby.Value.Id == (ulong)l.Id ? "already in that lobby"
                : null;
            Plugin.Log.LogInfo($"Invite from {from.Name} ({sender}) to lobby {(ulong)l.Id}" + (skipped == null ? "" : $", not shown: {skipped}"));
            if (skipped != null) return;
            quietUntil[sender] = now.AddMinutes(1);
            pendingSender = sender;
            PendingInvite = l;
            PendingInviteFrom = from.Name;
        }

        public void IgnoreInvite()
        {
            quietUntil[pendingSender] = DateTime.UtcNow.AddMinutes(5);
            PendingInvite = null;
        }

        public void MuteInviter()
        {
            muted.Add(pendingSender);
            Plugin.Log.LogInfo($"Muted invites from {PendingInviteFrom} ({pendingSender})");
            PendingInvite = null;
        }

        bool IsMember(SteamId id) => lobby.HasValue && lobby.Value.Members.Any(m => m.Id == id);

        public async void Host()
        {
            if (busy || !Ready) return;
            busy = true;
            Status = "Creating lobby...";
            try
            {
                Leave();
                var created = await SteamMatchmaking.CreateLobbyAsync(MaxPlayers);
                if (!created.HasValue) { Status = "Steam could not create a lobby"; return; }
                var l = created.Value;
                l.SetFriendsOnly();
                l.SetJoinable(true);
                l.SetData("avi_mp_version", Protocol.Version);
                lobby = l;
                Status = "Hosting";
            }
            catch (Exception e) { Status = "Hosting failed: " + e.Message; Plugin.Log.LogError(e); }
            finally { busy = false; }
        }

        public void Join(string code)
        {
            if (ulong.TryParse((code ?? "").Trim(), out var id)) Join((SteamId)id);
            else Status = "That is not a lobby code";
        }

        public async void Join(SteamId id)
        {
            if (busy || !Ready) return;
            busy = true;
            PendingInvite = null;
            Status = "Joining...";
            try
            {
                Leave();
                var joined = await SteamMatchmaking.JoinLobbyAsync(id);
                if (!joined.HasValue) { Status = "Could not join that lobby"; return; }
                var version = joined.Value.GetData("avi_mp_version");
                if (version != Protocol.Version)
                {
                    joined.Value.Leave();
                    Status = "The host uses a different mod version";
                    return;
                }
                lobby = joined;
                Status = "Joined";
            }
            catch (Exception e) { Status = "Joining failed: " + e.Message; Plugin.Log.LogError(e); }
            finally { busy = false; }
        }

        public void Leave()
        {
            if (lobby.HasValue) Leaving?.Invoke();
            if (lobby.HasValue && Ready) lobby.Value.Leave();
            lobby = null;
            foreach (var id in Peers.Keys.ToList()) Drop(id);
            Status = "Not connected";
        }

        void Drop(ulong id)
        {
            Peers.TryGetValue(id, out var name);
            Peers.Remove(id);
            if (Ready) SteamNetworking.CloseP2PSessionWithUser(id);
            PeerLeft?.Invoke(id, name);
        }

        public void Invite()
        {
            if (lobby.HasValue) SteamFriends.OpenGameInviteOverlay(lobby.Value.Id);
        }

        public void RefreshPeers()
        {
            if (!lobby.HasValue || !Ready) return;
            var now = lobby.Value.Members.Where(m => m.Id != SteamClient.SteamId).ToDictionary(m => m.Id.Value, m => m.Name);
            foreach (var gone in Peers.Keys.Where(k => !now.ContainsKey(k)).ToList()) Drop(gone);
            foreach (var p in now)
            {
                bool isNew = !Peers.ContainsKey(p.Key);
                Peers[p.Key] = p.Value;
                if (isNew) PeerJoined?.Invoke(p.Value);
            }
        }

        public void Send(ulong peer, byte[] data, bool reliable)
        {
            if (!SteamNetworking.SendP2PPacket(peer, data, data.Length, Channel, reliable ? P2PSend.Reliable : P2PSend.UnreliableNoDelay))
                Plugin.Log.LogWarning($"Steam refused a {data.Length}-byte packet");
        }

        public void Receive(Action<ulong, byte[]> handler)
        {
            if (!Ready) return;
            for (int i = 0; i < 500 && SteamNetworking.IsP2PPacketAvailable(Channel); i++)
            {
                var packet = SteamNetworking.ReadP2PPacket(Channel);
                if (packet.HasValue && Peers.ContainsKey(packet.Value.SteamId)) handler(packet.Value.SteamId, packet.Value.Data);
            }
        }
    }
}
