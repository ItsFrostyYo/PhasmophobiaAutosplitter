using System;
using System.Collections.Generic;

namespace LiveSplit.PhasmophobiaAutosplitter
{
    internal sealed class PhasmophobiaMemoryLayout
    {
        public PhasmophobiaMemoryLayout(
            int levelAreasArrayOffset,
            int levelControllerKeyOffset,
            int playerDeadPlayerOffset,
            int networkPlayerLocalPlayerOffset,
            int firstPersonControllerOffset,
            int pcMenuOffset,
            int gameControllerPrimaryFlagOffset,
            int gameControllerSecondaryFlagOffset,
            int mapControllerPlayersListOffset,
            int cctvTruckPlayersListOffset,
            int serverManagerLeaveButtonOffset,
            int serverManagerStartGameButtonOffset)
        {
            LevelAreasArrayOffset = levelAreasArrayOffset;
            LevelControllerKeyOffset = levelControllerKeyOffset;
            PlayerDeadPlayerOffset = playerDeadPlayerOffset;
            NetworkPlayerLocalPlayerOffset = networkPlayerLocalPlayerOffset;
            FirstPersonControllerOffset = firstPersonControllerOffset;
            PcMenuOffset = pcMenuOffset;
            GameControllerPrimaryFlagOffset = gameControllerPrimaryFlagOffset;
            GameControllerSecondaryFlagOffset = gameControllerSecondaryFlagOffset;
            MapControllerPlayersListOffset = mapControllerPlayersListOffset;
            CctvTruckPlayersListOffset = cctvTruckPlayersListOffset;
            ServerManagerLeaveButtonOffset = serverManagerLeaveButtonOffset;
            ServerManagerStartGameButtonOffset = serverManagerStartGameButtonOffset;
        }

        public int LevelAreasArrayOffset { get; }
        public int LevelControllerKeyOffset { get; }
        public int PlayerDeadPlayerOffset { get; }
        public int NetworkPlayerLocalPlayerOffset { get; }
        public int FirstPersonControllerOffset { get; }
        public int PcMenuOffset { get; }
        public int GameControllerPrimaryFlagOffset { get; }
        public int GameControllerSecondaryFlagOffset { get; }
        public int MapControllerPlayersListOffset { get; }
        public int CctvTruckPlayersListOffset { get; }
        public int ServerManagerLeaveButtonOffset { get; }
        public int ServerManagerStartGameButtonOffset { get; }
        public bool UsesNestedLocalPlayer => NetworkPlayerLocalPlayerOffset != 0;
    }

    internal sealed class PhasmophobiaBuildProfile
    {
        public PhasmophobiaBuildProfile(
            string gameVersion,
            string gameAssemblySha256,
            int levelControllerTypeInfoRva,
            int mapControllerTypeInfoRva,
            int cctvControllerTypeInfoRva,
            int loadingControllerTypeInfoRva,
            int mainManagerTypeInfoRva,
            int gameControllerTypeInfoRva,
            PhasmophobiaMemoryLayout memoryLayout,
            int connectToServerTypeInfoRva = 0)
        {
            GameVersion = gameVersion;
            GameAssemblySha256 = gameAssemblySha256;
            LevelControllerTypeInfoRva = levelControllerTypeInfoRva;
            MapControllerTypeInfoRva = mapControllerTypeInfoRva;
            CCTVControllerTypeInfoRva = cctvControllerTypeInfoRva;
            LoadingControllerTypeInfoRva = loadingControllerTypeInfoRva;
            MainManagerTypeInfoRva = mainManagerTypeInfoRva;
            GameControllerTypeInfoRva = gameControllerTypeInfoRva;
            ConnectToServerTypeInfoRva = connectToServerTypeInfoRva;
            MemoryLayout = memoryLayout ?? throw new ArgumentNullException(nameof(memoryLayout));
        }

        public string GameVersion { get; }
        public string GameAssemblySha256 { get; }
        public int LevelControllerTypeInfoRva { get; }
        public int MapControllerTypeInfoRva { get; }
        public int CCTVControllerTypeInfoRva { get; }
        public int LoadingControllerTypeInfoRva { get; }
        public int MainManagerTypeInfoRva { get; }
        public int GameControllerTypeInfoRva { get; }
        public int ConnectToServerTypeInfoRva { get; }
        public PhasmophobiaMemoryLayout MemoryLayout { get; }
    }

    internal static class PhasmophobiaBuildProfiles
    {
        public static readonly PhasmophobiaMemoryLayout Legacy016Layout = new PhasmophobiaMemoryLayout(
            levelAreasArrayOffset: 0xA8,
            levelControllerKeyOffset: 0xE0,
            playerDeadPlayerOffset: 0xB8,
            networkPlayerLocalPlayerOffset: 0,
            firstPersonControllerOffset: 0x128,
            pcMenuOffset: 0x150,
            gameControllerPrimaryFlagOffset: 0xF8,
            gameControllerSecondaryFlagOffset: 0xF9,
            mapControllerPlayersListOffset: 0x28,
            cctvTruckPlayersListOffset: 0x100,
            serverManagerLeaveButtonOffset: 0xD0,
            serverManagerStartGameButtonOffset: 0xE8);

        public static readonly PhasmophobiaMemoryLayout V019Layout = new PhasmophobiaMemoryLayout(
            levelAreasArrayOffset: 0xB0,
            levelControllerKeyOffset: 0xE8,
            playerDeadPlayerOffset: 0xD8,
            networkPlayerLocalPlayerOffset: 0x110,
            firstPersonControllerOffset: 0x128,
            pcMenuOffset: 0x130,
            gameControllerPrimaryFlagOffset: 0x100,
            gameControllerSecondaryFlagOffset: 0x101,
            mapControllerPlayersListOffset: 0x28,
            cctvTruckPlayersListOffset: 0x100,
            serverManagerLeaveButtonOffset: 0xD0,
            serverManagerStartGameButtonOffset: 0xE8);

        public static readonly PhasmophobiaMemoryLayout V021Layout = new PhasmophobiaMemoryLayout(
            levelAreasArrayOffset: 0xB0,
            levelControllerKeyOffset: 0xE8,
            playerDeadPlayerOffset: 0xE0,
            networkPlayerLocalPlayerOffset: 0x118,
            firstPersonControllerOffset: 0x120,
            pcMenuOffset: 0x128,
            gameControllerPrimaryFlagOffset: 0x100,
            gameControllerSecondaryFlagOffset: 0x101,
            mapControllerPlayersListOffset: 0x40,
            cctvTruckPlayersListOffset: 0x108,
            serverManagerLeaveButtonOffset: 0xE8,
            serverManagerStartGameButtonOffset: 0x100);

        public static readonly PhasmophobiaMemoryLayout CurrentLayout = V021Layout;

        public static readonly PhasmophobiaBuildProfile Legacy01612 = new PhasmophobiaBuildProfile(
            gameVersion: "0.16.1.2",
            gameAssemblySha256: "5B8FF13ADF4A758939B6EC7578177D3858DA2AE9CCB895E7D01C6FDA19504F60",
            levelControllerTypeInfoRva: 0x05CC4E78,
            mapControllerTypeInfoRva: 0x05CCC640,
            cctvControllerTypeInfoRva: 0x05CDC8F0,
            loadingControllerTypeInfoRva: 0x05CC8988,
            mainManagerTypeInfoRva: 0x05CCBEA8,
            gameControllerTypeInfoRva: 0x05D212F8,
            memoryLayout: Legacy016Layout);

        public static readonly PhasmophobiaBuildProfile V01900 = new PhasmophobiaBuildProfile(
            gameVersion: "0.19.0.0",
            gameAssemblySha256: "4CBB1C067A167B31DDAA808C3B4B9A3AEC7824F8D6863C9D2D28872244EA644B",
            levelControllerTypeInfoRva: 0x064106B8,
            mapControllerTypeInfoRva: 0x064190D8,
            cctvControllerTypeInfoRva: 0x06425EB0,
            loadingControllerTypeInfoRva: 0x064146C8,
            mainManagerTypeInfoRva: 0x06418868,
            gameControllerTypeInfoRva: 0x06471B98,
            memoryLayout: V019Layout);

        public static readonly PhasmophobiaBuildProfile V01901 = new PhasmophobiaBuildProfile(
            gameVersion: "0.19.0.1",
            gameAssemblySha256: "C0C2F30492884000C3079440FE5F4F9375F541F22F70F6546CA4D1DBF3175848",
            levelControllerTypeInfoRva: 0x064A9B00,
            mapControllerTypeInfoRva: 0x064B25F0,
            cctvControllerTypeInfoRva: 0x064BF3D8,
            loadingControllerTypeInfoRva: 0x064ADBE8,
            mainManagerTypeInfoRva: 0x064B1D80,
            gameControllerTypeInfoRva: 0x0650AA40,
            memoryLayout: V019Layout);

        public static readonly PhasmophobiaBuildProfile V01910 = new PhasmophobiaBuildProfile(
            gameVersion: "0.19.1.0",
            gameAssemblySha256: "E300EDA993F2479922628F1B44F59E60C156C240F5A07C7289C4BD0FE4B790C8",
            levelControllerTypeInfoRva: 0x06413350,
            mapControllerTypeInfoRva: 0x0641BE50,
            cctvControllerTypeInfoRva: 0x06428B38,
            loadingControllerTypeInfoRva: 0x06417440,
            mainManagerTypeInfoRva: 0x0641B5E0,
            gameControllerTypeInfoRva: 0x06473A98,
            memoryLayout: V019Layout);

        public static readonly PhasmophobiaBuildProfile V02100 = new PhasmophobiaBuildProfile(
            gameVersion: "0.21.0.0",
            gameAssemblySha256: "C87FB59B0107C0040C6BAFA3854E283EC850038019663496712BB44FAC508F5E",
            levelControllerTypeInfoRva: 0x06A25FE0,
            mapControllerTypeInfoRva: 0x06A2FF28,
            cctvControllerTypeInfoRva: 0x06A348E0,
            loadingControllerTypeInfoRva: 0x06A2ACE0,
            mainManagerTypeInfoRva: 0x06A2F500,
            gameControllerTypeInfoRva: 0x069DE300,
            memoryLayout: V021Layout);

        public static readonly PhasmophobiaBuildProfile Current = new PhasmophobiaBuildProfile(
            gameVersion: "0.21.0.1",
            gameAssemblySha256: "47FFA8851033A8575CD4DEC5831C3F6007BD66ECDE111B6E7576D76E0F86A4FA",
            levelControllerTypeInfoRva: 0x06A28108,
            mapControllerTypeInfoRva: 0x06A32050,
            cctvControllerTypeInfoRva: 0x06A36A08,
            loadingControllerTypeInfoRva: 0x06A2CE08,
            mainManagerTypeInfoRva: 0x06A31628,
            gameControllerTypeInfoRva: 0x069E0428,
            memoryLayout: V021Layout,
            connectToServerTypeInfoRva: 0x0699AC28);

        private static readonly Dictionary<string, PhasmophobiaBuildProfile> ProfilesByGameAssemblySha256 =
            new Dictionary<string, PhasmophobiaBuildProfile>(StringComparer.OrdinalIgnoreCase)
            {
                [Legacy01612.GameAssemblySha256] = Legacy01612,
                [V01900.GameAssemblySha256] = V01900,
                [V01901.GameAssemblySha256] = V01901,
                [V01910.GameAssemblySha256] = V01910,
                [V02100.GameAssemblySha256] = V02100,
                [Current.GameAssemblySha256] = Current,
            };

        public static PhasmophobiaBuildProfile FindByGameAssemblySha256(string gameAssemblySha256)
        {
            if (string.IsNullOrWhiteSpace(gameAssemblySha256))
                return null;

            ProfilesByGameAssemblySha256.TryGetValue(gameAssemblySha256.Trim(), out PhasmophobiaBuildProfile profile);
            return profile;
        }
    }
}
