using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace BonkDuel
{
    /// <summary>Thin wrapper over the Steamworks flat API in the game's own steam_api64.dll (already initialised by the game).</summary>
    internal static class Steam
    {
        const string Dll = "steam_api64";

        [DllImport(Dll)] static extern IntPtr SteamAPI_SteamMatchmaking_v009();
        [DllImport(Dll)] static extern IntPtr SteamAPI_SteamUtils_v010();
        [DllImport(Dll)] static extern IntPtr SteamAPI_SteamUser_v023();
        [DllImport(Dll)] static extern IntPtr SteamAPI_SteamFriends_v017();

        [DllImport(Dll)] static extern ulong SteamAPI_ISteamMatchmaking_CreateLobby(IntPtr self, int type, int maxMembers);
        [DllImport(Dll)] static extern ulong SteamAPI_ISteamMatchmaking_JoinLobby(IntPtr self, ulong lobby);
        [DllImport(Dll)] static extern void SteamAPI_ISteamMatchmaking_LeaveLobby(IntPtr self, ulong lobby);
        [DllImport(Dll)] static extern ulong SteamAPI_ISteamMatchmaking_RequestLobbyList(IntPtr self);
        [DllImport(Dll)] static extern void SteamAPI_ISteamMatchmaking_AddRequestLobbyListStringFilter(IntPtr self, [MarshalAs(UnmanagedType.LPUTF8Str)] string key, [MarshalAs(UnmanagedType.LPUTF8Str)] string value, int cmp);
        [DllImport(Dll)] static extern void SteamAPI_ISteamMatchmaking_AddRequestLobbyListDistanceFilter(IntPtr self, int filter);
        [DllImport(Dll)] static extern ulong SteamAPI_ISteamMatchmaking_GetLobbyByIndex(IntPtr self, int i);
        [DllImport(Dll)] [return: MarshalAs(UnmanagedType.I1)] static extern bool SteamAPI_ISteamMatchmaking_SetLobbyData(IntPtr self, ulong lobby, [MarshalAs(UnmanagedType.LPUTF8Str)] string key, [MarshalAs(UnmanagedType.LPUTF8Str)] string value);
        [DllImport(Dll)] static extern IntPtr SteamAPI_ISteamMatchmaking_GetLobbyData(IntPtr self, ulong lobby, [MarshalAs(UnmanagedType.LPUTF8Str)] string key);
        [DllImport(Dll)] static extern void SteamAPI_ISteamMatchmaking_SetLobbyMemberData(IntPtr self, ulong lobby, [MarshalAs(UnmanagedType.LPUTF8Str)] string key, [MarshalAs(UnmanagedType.LPUTF8Str)] string value);
        [DllImport(Dll)] static extern IntPtr SteamAPI_ISteamMatchmaking_GetLobbyMemberData(IntPtr self, ulong lobby, ulong user, [MarshalAs(UnmanagedType.LPUTF8Str)] string key);
        [DllImport(Dll)] static extern int SteamAPI_ISteamMatchmaking_GetNumLobbyMembers(IntPtr self, ulong lobby);
        [DllImport(Dll)] static extern ulong SteamAPI_ISteamMatchmaking_GetLobbyMemberByIndex(IntPtr self, ulong lobby, int i);
        [DllImport(Dll)] static extern ulong SteamAPI_ISteamMatchmaking_GetLobbyOwner(IntPtr self, ulong lobby);
        [DllImport(Dll)] [return: MarshalAs(UnmanagedType.I1)] static extern bool SteamAPI_ISteamMatchmaking_SetLobbyJoinable(IntPtr self, ulong lobby, [MarshalAs(UnmanagedType.I1)] bool joinable);

        [DllImport(Dll)] [return: MarshalAs(UnmanagedType.I1)] static extern bool SteamAPI_ISteamUtils_IsAPICallCompleted(IntPtr self, ulong call, [MarshalAs(UnmanagedType.I1)] out bool failed);
        [DllImport(Dll)] [return: MarshalAs(UnmanagedType.I1)] static extern bool SteamAPI_ISteamUtils_GetAPICallResult(IntPtr self, ulong call, IntPtr buf, int size, int expectedCallback, [MarshalAs(UnmanagedType.I1)] out bool failed);
        [DllImport(Dll)] static extern uint SteamAPI_ISteamUtils_GetServerRealTime(IntPtr self);
        [DllImport(Dll)] static extern ulong SteamAPI_ISteamUser_GetSteamID(IntPtr self);
        [DllImport(Dll)] static extern IntPtr SteamAPI_ISteamFriends_GetFriendPersonaName(IntPtr self, ulong user);

        /// <summary>False when the game could not initialise Steam (calling the API then would crash the game).</summary>
        public static bool Ready
        {
            get
            {
                try
                {
                    return SteamManager.Instance != null && SteamManager.initialized && SteamAPI_SteamMatchmaking_v009() != IntPtr.Zero && SteamAPI_SteamUtils_v010() != IntPtr.Zero;
                }
                catch { return false; }
            }
        }

        static IntPtr MM => SteamAPI_SteamMatchmaking_v009();
        static IntPtr Utils => SteamAPI_SteamUtils_v010();

        public static ulong Me => SteamAPI_ISteamUser_GetSteamID(SteamAPI_SteamUser_v023());
        public static uint ServerTime => SteamAPI_ISteamUtils_GetServerRealTime(Utils);
        public static string Name(ulong user) => Str(SteamAPI_ISteamFriends_GetFriendPersonaName(SteamAPI_SteamFriends_v017(), user));

        static string Str(IntPtr p) => p == IntPtr.Zero ? "" : Marshal.PtrToStringUTF8(p) ?? "";

        // ---- async calls, polled every frame
        public const int CbLobbyEnter = 504, CbLobbyMatchList = 510, CbLobbyCreated = 513;

        class Pending { public ulong Call; public int Cb; public int Size; public Action<byte[], bool> Done; }
        static readonly List<Pending> _pending = new();

        static void Track(ulong call, int cb, int size, Action<byte[], bool> done)
        {
            if (call == 0) { done(null, true); return; }
            _pending.Add(new Pending { Call = call, Cb = cb, Size = size, Done = done });
        }

        public static void Poll()
        {
            if (_pending.Count == 0 || !Ready) return;
            for (int i = _pending.Count - 1; i >= 0; i--)
            {
                var p = _pending[i];
                if (!SteamAPI_ISteamUtils_IsAPICallCompleted(Utils, p.Call, out var failed)) continue;
                _pending.RemoveAt(i);
                var buf = Marshal.AllocHGlobal(p.Size);
                try
                {
                    bool ok = !failed && SteamAPI_ISteamUtils_GetAPICallResult(Utils, p.Call, buf, p.Size, p.Cb, out failed) && !failed;
                    var bytes = new byte[p.Size];
                    Marshal.Copy(buf, bytes, 0, p.Size);
                    p.Done(bytes, !ok);
                }
                catch (Exception ex) { Plugin.Log.LogError(ex); }
                finally { Marshal.FreeHGlobal(buf); }
            }
        }

        // ---- lobby API
        public static void CreateLobby(Action<ulong> done) =>
            // LobbyCreated_t { int result; ulong lobby; }  (8-byte packing -> 16 bytes)
            Track(SteamAPI_ISteamMatchmaking_CreateLobby(MM, 2 /*public*/, 2), CbLobbyCreated, 16,
                (b, fail) => { if (fail || BitConverter.ToInt32(b, 0) != 1) Plugin.Log.LogWarning($"CreateLobby failed: fail={fail} result={(b == null ? -1 : BitConverter.ToInt32(b, 0))}"); done(fail || BitConverter.ToInt32(b, 0) != 1 ? 0 : BitConverter.ToUInt64(b, 8)); });

        public static void JoinLobby(ulong lobby, Action<bool> done) =>
            // LobbyEnter_t { ulong lobby; uint perms; bool locked; uint response; } -> response at 16
            Track(SteamAPI_ISteamMatchmaking_JoinLobby(MM, lobby), CbLobbyEnter, 24,
                (b, fail) => done(!fail && BitConverter.ToUInt32(b, 16) == 1));

        public static void FindLobbies(string key, string value, Action<List<ulong>> done)
        {
            SteamAPI_ISteamMatchmaking_AddRequestLobbyListStringFilter(MM, key, value, 0);
            SteamAPI_ISteamMatchmaking_AddRequestLobbyListDistanceFilter(MM, 3 /*worldwide*/);
            Track(SteamAPI_ISteamMatchmaking_RequestLobbyList(MM), CbLobbyMatchList, 4, (b, fail) =>
            {
                var list = new List<ulong>();
                if (!fail)
                {
                    int n = BitConverter.ToInt32(b, 0);
                    for (int i = 0; i < n; i++) list.Add(SteamAPI_ISteamMatchmaking_GetLobbyByIndex(MM, i));
                }
                done(list);
            });
        }

        public static void Leave(ulong lobby) => SteamAPI_ISteamMatchmaking_LeaveLobby(MM, lobby);
        public static void SetData(ulong lobby, string k, string v) => SteamAPI_ISteamMatchmaking_SetLobbyData(MM, lobby, k, v);
        public static string GetData(ulong lobby, string k) => Str(SteamAPI_ISteamMatchmaking_GetLobbyData(MM, lobby, k));
        public static void SetMine(ulong lobby, string k, string v) => SteamAPI_ISteamMatchmaking_SetLobbyMemberData(MM, lobby, k, v);
        public static string GetMember(ulong lobby, ulong user, string k) => Str(SteamAPI_ISteamMatchmaking_GetLobbyMemberData(MM, lobby, user, k));
        public static ulong Owner(ulong lobby) => SteamAPI_ISteamMatchmaking_GetLobbyOwner(MM, lobby);
        public static void SetJoinable(ulong lobby, bool j) => SteamAPI_ISteamMatchmaking_SetLobbyJoinable(MM, lobby, j);

        public static List<ulong> Members(ulong lobby)
        {
            var list = new List<ulong>();
            int n = SteamAPI_ISteamMatchmaking_GetNumLobbyMembers(MM, lobby);
            for (int i = 0; i < n; i++) list.Add(SteamAPI_ISteamMatchmaking_GetLobbyMemberByIndex(MM, lobby, i));
            return list;
        }
    }
}
