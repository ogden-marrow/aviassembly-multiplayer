// Empty declarations of the Steam library that ships with the game.
using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Steamworks.Data;

namespace Steamworks
{
    public struct SteamId
    {
        public ulong Value;
        public static implicit operator SteamId(ulong value) => default;
        public static implicit operator ulong(SteamId value) => default;
    }
    public struct Friend { public SteamId Id; public string Name => null; }
    public enum P2PSend { Unreliable, UnreliableNoDelay, Reliable, ReliableWithBuffering }
    public static class SteamClient { public static bool IsValid => false; public static SteamId SteamId => default; }
    public class SteamFriends
    {
        public static event Action<Lobby, SteamId> OnGameLobbyJoinRequested { add { } remove { } }
        public static void OpenGameInviteOverlay(SteamId lobby) { }
    }
    public class SteamMatchmaking
    {
        public static event Action<Friend, Lobby> OnLobbyInvite { add { } remove { } }
        public static Task<Lobby?> CreateLobbyAsync(int maxMembers = 100) => null;
        public static Task<Lobby?> JoinLobbyAsync(SteamId lobbyId) => null;
    }
    public class SteamNetworking
    {
        public static Action<SteamId> OnP2PSessionRequest;
        public static bool AllowP2PPacketRelay(bool allow) => false;
        public static bool AcceptP2PSessionWithUser(SteamId user) => false;
        public static bool CloseP2PSessionWithUser(SteamId user) => false;
        public static bool IsP2PPacketAvailable(int channel = 0) => false;
        public static P2Packet? ReadP2PPacket(int channel = 0) => null;
        public static bool SendP2PPacket(SteamId steamid, byte[] data, int length = -1, int nChannel = 0, P2PSend sendType = P2PSend.Reliable) => false;
    }
}

namespace Steamworks.Data
{
    public struct P2Packet { public SteamId SteamId; public byte[] Data; }
    public struct Lobby
    {
        public SteamId Id => default;
        public IEnumerable<Friend> Members => null;
        public Friend Owner => default;
        public void Leave() { }
        public string GetData(string key) => null;
        public bool SetData(string key, string value) => false;
        public bool SetFriendsOnly() => false;
        public bool SetJoinable(bool b) => false;
    }
}
