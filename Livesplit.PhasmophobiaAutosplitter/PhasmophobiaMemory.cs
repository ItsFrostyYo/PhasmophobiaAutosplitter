using System;
using System.IO;
using System.Security.Cryptography;
using System.Collections.Generic;
using System.Threading.Tasks;
using Voxif.AutoSplitter;
using Voxif.Helpers.MemoryScan;
using System.Linq;
using System.Runtime.InteropServices;
using Voxif.IO;
using Voxif.Memory;
using LiveSplit.PhasmophobiaDynamicLookup;

namespace LiveSplit.PhasmophobiaAutosplitter
{
    internal enum LoadRemovalState
    {
        None,
        FirstLoading,
        InLobby,
        SecondLoading
    }

    public class PhasmophobiaMemory : Memory
    {
        protected override string[] ProcessNames => new[] { "Phasmophobia" };

        private static readonly int[] PlayerBoolOffsets = { 0x28, 0x29, 0x2A };
        private static readonly int[] FirstPersonBoolOffsets = { 0x20, 0x21, 0x22, 0x23, 0x24, 0x40, 0x50, 0x51, 0x90, 0x91 };
        private static readonly int[] PcMenuBoolOffsets = { 0x20, 0x21 };
        private const int Il2CppClassStaticFieldsOffset = 0xB8;
        private const int SingletonStaticFieldOffset = 0x0;
        private const int LobbyStableFramesRequired = 20;
        private const int ListItemsOffset = 0x10;
        private const int ListSizeOffset = 0x18;
        private const int ArrayDataOffset = 0x20;
        private const int ArrayLengthOffset = 0x18;
        private const int LevelAreaExitLevelOffset = 0x38;
        private const int ExitLevelTruckUnloadFlagOffset = 0x28;
        private const int ExitLevelTriggerOffset = 0x30;
        private const int ExitLevelTriggerPlayersListOffset = 0x20;
        private static readonly int[] CctvTruckBoolOffsets = { 0x90, 0xA0, 0xA1 };
        private const int CctvTruckPresenceOffsetIndex = 1; // 0xA0
        private const int PlayerPhotonViewOffset = 0x20;
        private const int PhotonViewIsMineOffset = 0x68;
        private const int MainManagerServerManagerOffset = 0x50;
        private const int MainManagerLevelSelectionManagerOffset = 0x58;
        private const int ServerManagerDebriefingViewOffset = 0x30;
        private const int ServerManagerDebriefingButtonOffset = 0x108;
        private const int UiContainerRootGameObjectOffset = 0xD0;
        private const int UiContainerVisibilityStateOffset = 0x58;
        private const int UiContainerVisibleState = 0;
        private const int LoadingControllerPcLoadingCanvasOffset = 0x20;
        private const int LoadingControllerPcLoadingFadeOffset = 0x28;
        private const int UnityObjectCachedPtrOffset = 0x10;
        private const int NativeGameObjectActiveSelfOffset = 0x56;
        private const int UnityTimeFrameCountOffset = 0xC8;
        private const int UnityTimeRenderedFrameCountOffset = 0xD0;
        private const int RenderedFramesAfterOverlayRequired = 2;
        private const int LocalPcPlayerJournalControllerOffset = 0x108;
        private const int LocalJournalControllerJournalOffset = 0x30;
        private const int LocalJournalControllerStateOneOffset = 0x38;
        private const int LocalJournalControllerStateTwoOffset = 0x39;
        private const int JournalControllerJournalMenuOffset = 0x48;
        private const int JournalControllerOpenStateOffset = 0xB0;
        private const int ConnectToServerPrimaryMenuOffset = 0x28;
        private const int ConnectToServerMenuObjectsOffset = 0x30;
        private const int ConnectToServerSecondaryMenuOffset = 0x38;
        private const int ConnectToServerTertiaryMenuOffset = 0x40;
        private const int VirtualKeyLeftMouse = 0x01;
        private const int VirtualKeyJournal = 0x4A; // J
        private const int SelectableInteractableOffset = 0xD8;
        private const int SelectableEnableCalledOffset = 0x20;
        private const int SelectableIsPointerDownOffset = 0xF1;
        private const int MaxLevelAreaCount = 512;
        private const int MaxPlayerListCount = 64;
        private const int MaxTriggerPlayersCount = 64;
        private const int MaxMainMenuObjects = 32;
        private static readonly TimeSpan PointerInitRetryDelay = TimeSpan.FromSeconds(1);
        private static readonly TimeSpan DynamicValidationTimeout = TimeSpan.FromSeconds(60);
        private const int DynamicValidationFramesRequired = 15;
        private const int DynamicLookupTimeoutMs = 5000;
        private const int PauseMenuRecentFrames = 120;
        private static readonly TimeSpan LoadRemovalSecondPauseTimeout = TimeSpan.FromSeconds(45);
        private static readonly bool EnableVerboseDiagnosticLogging = false;

        private readonly PhasmophobiaSettings settings;
        private DateTime nextPointerInitAttempt = DateTime.MinValue;
        private PhasmophobiaBuildProfile activeBuildProfile;
        private string activeGameAssemblySha256;
        private string activeGameAssemblyPath;
        private bool buildDetectionComplete;
        private bool unsupportedBuild;
        private bool dynamicLookupAttempted;
        private Task<DynamicLookupResult> dynamicLookupTask;
        private DynamicLookupResult dynamicLookupCandidate;
        private DateTime dynamicValidationDeadlineUtc = DateTime.MinValue;
        private int dynamicValidationFrames;
        private int processGeneration;

        private IntPtr levelControllerStaticAddress;
        private IntPtr mapControllerStaticAddress;
        private IntPtr cctvControllerStaticAddress;
        private IntPtr loadingControllerStaticAddress;
        private IntPtr mainManagerStaticAddress;
        private IntPtr gameControllerStaticAddress;
        private IntPtr connectToServerStaticAddress;
        private IntPtr renderedFrameCountAddress;

        private bool keySpawnedOld;
        private bool keySpawnedNew;
        private Vector2f moveInputOld;
        private Vector2f moveInputNew;
        private readonly bool[] pcMenuBoolOld = new bool[PcMenuBoolOffsets.Length];
        private readonly bool[] pcMenuBoolNew = new bool[PcMenuBoolOffsets.Length];
        private bool menuOpenOld;
        private bool menuOpenNew;
        private bool interactInputOld;
        private bool interactInputNew;
        private bool journalOpenOld;
        private bool journalOpenNew;
        private bool journalKeyOld;
        private bool journalKeyNew;
        private readonly bool[] journalControllerStateOld = new bool[3];
        private readonly bool[] journalControllerStateNew = new bool[3];
        private readonly bool[] playerBoolOld = new bool[PlayerBoolOffsets.Length];
        private readonly bool[] playerBoolNew = new bool[PlayerBoolOffsets.Length];
        private readonly bool[] firstPersonBoolOld = new bool[FirstPersonBoolOffsets.Length];
        private readonly bool[] firstPersonBoolNew = new bool[FirstPersonBoolOffsets.Length];
        private bool playerSignalPrimed;
        private bool loadingFlagOld;
        private bool loadingFlagNew;
        private bool loadingSignalAvailable;
        private bool loadingCanvasActiveOld;
        private bool loadingCanvasActiveNew;
        private bool loadingCanvasActiveAvailable;
        private bool loadingFadeActiveOld;
        private bool loadingFadeActiveNew;
        private bool loadingFadeActiveAvailable;
        private bool contractInputReady;
        private bool startArmedForMapLoad;
        private bool sawTruckKeySinceStart;
        private bool truckLoadedStartEdge;
        private bool exitLevelFlagOld;
        private bool exitLevelFlagNew;
        private bool exitSignalAvailable;
        private bool exitTriggerHasPlayersOld;
        private bool exitTriggerHasPlayersNew;
        private bool exitTriggerContainsLocalPlayerOld;
        private bool exitTriggerContainsLocalPlayerNew;
        private bool exitTriggerSignalAvailable;
        private bool localPlayerInTruckListOld;
        private bool localPlayerInTruckListNew;
        private readonly bool[] cctvTruckBoolOld = new bool[CctvTruckBoolOffsets.Length];
        private readonly bool[] cctvTruckBoolNew = new bool[CctvTruckBoolOffsets.Length];
        private bool sawTruckPresenceDropSinceStart;
        private bool sawTruckPresenceReturnSinceStart;
        private bool sawTruckUnloadSignalSinceStart;
        private bool sawTruckExitTriggerSignalSinceStart;
        private bool pendingResetAfterNonEndLeave;
        private int lobbyStableFrameCount;
        private int pauseMenuLikelyFramesAgo = int.MaxValue;
        private bool shouldReset;
        private bool suppressResetUntilNextStart;
        private bool startGameButtonDownOld;
        private bool startGameButtonDownNew;
        private bool startGameButtonEnabledOld;
        private bool startGameButtonEnabledNew;
        private bool startGameButtonInteractableOld;
        private bool startGameButtonInteractableNew;
        private bool leaveLobbyButtonDownOld;
        private bool leaveLobbyButtonDownNew;
        private bool leaveLobbyButtonEnabledOld;
        private bool leaveLobbyButtonEnabledNew;
        private bool leaveLobbyButtonInteractableOld;
        private bool leaveLobbyButtonInteractableNew;
        private bool contractBoardAvailableOld;
        private bool contractBoardAvailableNew;
        private int debriefingViewVisibilityOld = -1;
        private int debriefingViewVisibilityNew = -1;
        private bool debriefingViewRootActiveNew;
        private bool debriefingViewRootActiveAvailable;
        private bool debriefingButtonReadyNew;
        private bool mainMenuBoardActiveNew;
        private bool gameControllerFlagF8Old;
        private bool gameControllerFlagF8New;
        private bool gameControllerFlagF9Old;
        private bool gameControllerFlagF9New;
        private IntPtr lastKnownLocalPlayer;
        private int framesSinceLocalPlayerSeen;
        private int localPlayerMissingInContractFrames;
        private bool deathLeaveLikelySinceStart;
        private bool localPlayerFirstPersonMissingNow;
        private bool localPlayerDeadBodyPresentNow;
        private bool localPlayerDeathEvidenceSeenSinceStart;

        private IntPtr lastLevelController;
        private bool sawLoadingIntoMap;
        private bool shouldSplit;
        private bool hasSplitThisRun;
        private bool hadLocalPlayerLastFrame;

        private LoadRemovalState loadRemovalState = LoadRemovalState.None;
        private DateTime loadRemovalSecondPauseStartUtc = DateTime.MinValue;
        private DateTime loadRemovalInLobbySinceUtc = DateTime.MinValue;
        private DateTime loadRemovalFirstPauseStartUtc = DateTime.MinValue;
        private int loadRemovalLobbyReadyConsecutiveFrames;
        private bool loadRemovalFirstLoadingSawDebriefHidden;
        private bool loadRemovalFirstLoadingRenderReleaseArmed;
        private int loadRemovalFirstLoadingRenderBaseline;
        private int renderedFrameCountNew;
        private bool renderedFrameCountAvailable;
        private bool loadRemovalExpectDebrief;
        public bool pointersInitialized;
        public bool startedTimerBefore;
        public Action<string> OnUnsupportedBuildWarning { get; set; }
        public Action<bool, string> OnCompatibilityResult { get; set; }

        private PhasmophobiaMemoryLayout ActiveMemoryLayout =>
            activeBuildProfile?.MemoryLayout ?? PhasmophobiaBuildProfiles.CurrentLayout;
        public PhasmophobiaMemory(Logger logger, PhasmophobiaSettings settings) : base(logger)
        {
            this.settings = settings;

            OnHook += delegate
            {
                processGeneration++;
                pointersInitialized = false;
                nextPointerInitAttempt = DateTime.MinValue;
                buildDetectionComplete = false;
                unsupportedBuild = false;
                dynamicLookupAttempted = false;
                dynamicLookupTask = null;
                dynamicLookupCandidate = null;
                dynamicValidationDeadlineUtc = DateTime.MinValue;
                dynamicValidationFrames = 0;
                TryInitPointers(force: true);
            };

            OnExit += delegate
            {
                processGeneration++;
                pointersInitialized = false;
                levelControllerStaticAddress = IntPtr.Zero;
                mapControllerStaticAddress = IntPtr.Zero;
                cctvControllerStaticAddress = IntPtr.Zero;
                loadingControllerStaticAddress = IntPtr.Zero;
                mainManagerStaticAddress = IntPtr.Zero;
                gameControllerStaticAddress = IntPtr.Zero;
                connectToServerStaticAddress = IntPtr.Zero;
                renderedFrameCountAddress = IntPtr.Zero;
                activeBuildProfile = null;
                activeGameAssemblySha256 = null;
                activeGameAssemblyPath = null;
                nextPointerInitAttempt = DateTime.MinValue;
                buildDetectionComplete = false;
                unsupportedBuild = false;
                dynamicLookupAttempted = false;
                dynamicLookupTask = null;
                dynamicLookupCandidate = null;
                dynamicValidationDeadlineUtc = DateTime.MinValue;
                dynamicValidationFrames = 0;

                // Closing or losing the game process must never alter the LiveSplit run.
                shouldSplit = false;
                shouldReset = false;
                suppressResetUntilNextStart = false;
                lastKnownLocalPlayer = IntPtr.Zero;
                framesSinceLocalPlayerSeen = int.MaxValue;
                localPlayerMissingInContractFrames = 0;
                deathLeaveLikelySinceStart = false;
                localPlayerFirstPersonMissingNow = false;
                localPlayerDeadBodyPresentNow = false;
                localPlayerDeathEvidenceSeenSinceStart = false;
                // Clear per-process transient signals without wiping run state flags that must be consumed.
                keySpawnedOld = false;
                keySpawnedNew = false;
                moveInputOld = default(Vector2f);
                moveInputNew = default(Vector2f);
                menuOpenOld = false;
                menuOpenNew = false;
                interactInputOld = false;
                interactInputNew = false;
                journalOpenOld = false;
                journalOpenNew = false;
                journalKeyOld = false;
                journalKeyNew = false;
                Array.Clear(journalControllerStateOld, 0, journalControllerStateOld.Length);
                Array.Clear(journalControllerStateNew, 0, journalControllerStateNew.Length);
                playerSignalPrimed = false;
                loadingFlagOld = false;
                loadingFlagNew = false;
                loadingSignalAvailable = false;
                contractInputReady = false;
                startArmedForMapLoad = false;
                truckLoadedStartEdge = false;
                exitLevelFlagOld = false;
                exitLevelFlagNew = false;
                exitSignalAvailable = false;
                exitTriggerHasPlayersOld = false;
                exitTriggerHasPlayersNew = false;
                exitTriggerContainsLocalPlayerOld = false;
                exitTriggerContainsLocalPlayerNew = false;
                exitTriggerSignalAvailable = false;
                localPlayerInTruckListOld = false;
                localPlayerInTruckListNew = false;
                Array.Clear(cctvTruckBoolOld, 0, cctvTruckBoolOld.Length);
                Array.Clear(cctvTruckBoolNew, 0, cctvTruckBoolNew.Length);
                sawTruckPresenceDropSinceStart = false;
                sawTruckPresenceReturnSinceStart = false;
                sawTruckUnloadSignalSinceStart = false;
                sawTruckExitTriggerSignalSinceStart = false;
                pendingResetAfterNonEndLeave = false;
                lobbyStableFrameCount = 0;
                pauseMenuLikelyFramesAgo = int.MaxValue;
                startGameButtonDownOld = false;
                startGameButtonDownNew = false;
                startGameButtonEnabledOld = false;
                startGameButtonEnabledNew = false;
                startGameButtonInteractableOld = false;
                startGameButtonInteractableNew = false;
                leaveLobbyButtonDownOld = false;
                leaveLobbyButtonDownNew = false;
                leaveLobbyButtonEnabledOld = false;
                leaveLobbyButtonEnabledNew = false;
                leaveLobbyButtonInteractableOld = false;
                leaveLobbyButtonInteractableNew = false;
                contractBoardAvailableOld = false;
                contractBoardAvailableNew = false;
                debriefingViewRootActiveNew = false;
                debriefingViewRootActiveAvailable = false;
                debriefingButtonReadyNew = false;
                mainMenuBoardActiveNew = false;
                gameControllerFlagF8Old = false;
                gameControllerFlagF8New = false;
                gameControllerFlagF9Old = false;
                gameControllerFlagF9New = false;
                lastLevelController = IntPtr.Zero;
                hadLocalPlayerLastFrame = false;
                localPlayerMissingInContractFrames = 0;
                deathLeaveLikelySinceStart = false;
                localPlayerFirstPersonMissingNow = false;
                localPlayerDeadBodyPresentNow = false;
                localPlayerDeathEvidenceSeenSinceStart = false;
                loadRemovalState = LoadRemovalState.None;
                loadRemovalFirstPauseStartUtc = DateTime.MinValue;
                loadRemovalSecondPauseStartUtc = DateTime.MinValue;
                loadRemovalInLobbySinceUtc = DateTime.MinValue;
                loadRemovalLobbyReadyConsecutiveFrames = 0;
                loadRemovalFirstLoadingSawDebriefHidden = false;
                loadRemovalFirstLoadingRenderReleaseArmed = false;
                loadRemovalFirstLoadingRenderBaseline = 0;
                loadRemovalExpectDebrief = false;

                Array.Clear(pcMenuBoolOld, 0, pcMenuBoolOld.Length);
                Array.Clear(pcMenuBoolNew, 0, pcMenuBoolNew.Length);
            };
        }

        public override bool Update()
        {
            if (!base.Update())
                return false;

            if (unsupportedBuild)
            {
                PollDynamicLookup();
                if (unsupportedBuild)
                    return true;
            }

            if (!unsupportedBuild
                && (!pointersInitialized
                    || mainManagerStaticAddress == IntPtr.Zero
                    || gameControllerStaticAddress == IntPtr.Zero
                    || (activeBuildProfile != null
                        && activeBuildProfile.ConnectToServerTypeInfoRva > 0
                        && connectToServerStaticAddress == IntPtr.Zero)))
                TryInitPointers();

            if (!pointersInitialized || game == null)
                return true;

            try
            {
                UpdateSignals();
            }
            catch (Exception ex)
            {
                logger?.Log("Memory update error: " + ex.Message);
            }

            return true;
        }

        public bool ShouldStart()
        {
            if (!pointersInitialized || startedTimerBefore || !sawLoadingIntoMap || !startArmedForMapLoad)
                return false;

            // Ignore lobby/menu transitions; contract start must come from an in-contract state.
            if (IsLobbyUiActive())
                return false;

            if (settings != null && !settings.EnableStartSplit)
                return false;

            // Obsolete contract-initialization start retained for reference only.
            // It fired before the player supplied input and is intentionally disabled.
            // if (truckLoadedStartEdge)
            //     return MarkStart("Start: contract initialized");
            // if ((!loadingSignalAvailable || !loadingFlagNew) && HasUnfreezeEdge())
            //     return MarkStart("Start: player unfreeze candidate");

            if (contractInputReady && TryGetContractInputEdge(out string inputKind))
                return MarkStart("Start: first " + inputKind + " input after contract load");

            return false;
        }

        public bool ShouldSplitEnd()
        {
            if (!startedTimerBefore || !shouldSplit)
                return false;

            shouldSplit = false;
            hasSplitThisRun = true;
            // Keep reset suppression behavior independent of Multi-Contract;
            // multi-contract lobby reset protection is handled separately.
            suppressResetUntilNextStart = settings == null || !settings.EnableMultiContract;
            sawTruckKeySinceStart = false;
            sawTruckUnloadSignalSinceStart = false;
            sawTruckExitTriggerSignalSinceStart = false;
            sawTruckPresenceDropSinceStart = false;
            sawTruckPresenceReturnSinceStart = false;
            exitTriggerContainsLocalPlayerOld = false;
            exitTriggerContainsLocalPlayerNew = false;
            localPlayerInTruckListOld = false;
            localPlayerInTruckListNew = false;
            pendingResetAfterNonEndLeave = false;
            if (settings != null && settings.EnableLoadTimeRemoval)
            {
                loadRemovalState = LoadRemovalState.FirstLoading;
                loadRemovalFirstPauseStartUtc = DateTime.UtcNow;
                loadRemovalLobbyReadyConsecutiveFrames = 0;
                loadRemovalFirstLoadingSawDebriefHidden = false;
                loadRemovalFirstLoadingRenderReleaseArmed = false;
                loadRemovalFirstLoadingRenderBaseline = 0;
                loadRemovalExpectDebrief = true;
                logger?.Log("Load removal: split -> pausing for load");
            }
            logger?.Log("Split fired");
            return true;
        }

        public bool HasSplitOccurredThisRun() => hasSplitThisRun;

        public bool ShouldResetOnLeave()
        {
            if (suppressResetUntilNextStart)
            {
                shouldReset = false;
                return false;
            }

            if (!shouldReset)
                return false;

            shouldReset = false;
            logger?.Log("Reset candidate: at lobby / out of contract");
            return true;
        }

        public void ResetRunState()
        {
            startedTimerBefore = false;
            shouldSplit = false;
            sawLoadingIntoMap = false;
            hasSplitThisRun = false;
            hadLocalPlayerLastFrame = false;
            loadRemovalState = LoadRemovalState.None;
            loadRemovalFirstPauseStartUtc = DateTime.MinValue;
            loadRemovalSecondPauseStartUtc = DateTime.MinValue;
            loadRemovalInLobbySinceUtc = DateTime.MinValue;
            loadRemovalLobbyReadyConsecutiveFrames = 0;
            loadRemovalFirstLoadingSawDebriefHidden = false;
            loadRemovalFirstLoadingRenderReleaseArmed = false;
            loadRemovalFirstLoadingRenderBaseline = 0;
            loadRemovalExpectDebrief = false;

            keySpawnedOld = false;
            keySpawnedNew = false;
            moveInputOld = default(Vector2f);
            moveInputNew = default(Vector2f);
            menuOpenOld = false;
            menuOpenNew = false;
            interactInputOld = false;
            interactInputNew = false;
            journalOpenOld = false;
            journalOpenNew = false;
            journalKeyOld = false;
            journalKeyNew = false;
            Array.Clear(journalControllerStateOld, 0, journalControllerStateOld.Length);
            Array.Clear(journalControllerStateNew, 0, journalControllerStateNew.Length);
            playerSignalPrimed = false;
            loadingFlagOld = false;
            loadingFlagNew = false;
            loadingSignalAvailable = false;
            contractInputReady = false;
            startArmedForMapLoad = false;
            sawTruckKeySinceStart = false;
            truckLoadedStartEdge = false;
            exitLevelFlagOld = false;
            exitLevelFlagNew = false;
            exitSignalAvailable = false;
            exitTriggerHasPlayersOld = false;
            exitTriggerHasPlayersNew = false;
            exitTriggerContainsLocalPlayerOld = false;
            exitTriggerContainsLocalPlayerNew = false;
            exitTriggerSignalAvailable = false;
            localPlayerInTruckListOld = false;
            localPlayerInTruckListNew = false;
            Array.Clear(cctvTruckBoolOld, 0, cctvTruckBoolOld.Length);
            Array.Clear(cctvTruckBoolNew, 0, cctvTruckBoolNew.Length);
            sawTruckPresenceDropSinceStart = false;
            sawTruckPresenceReturnSinceStart = false;
            deathLeaveLikelySinceStart = false;
            localPlayerMissingInContractFrames = 0;
            localPlayerFirstPersonMissingNow = false;
            localPlayerDeadBodyPresentNow = false;
            localPlayerDeathEvidenceSeenSinceStart = false;
            sawTruckUnloadSignalSinceStart = false;
            sawTruckExitTriggerSignalSinceStart = false;
            pendingResetAfterNonEndLeave = false;
            lobbyStableFrameCount = 0;
            pauseMenuLikelyFramesAgo = int.MaxValue;
            startGameButtonDownOld = false;
            startGameButtonDownNew = false;
            startGameButtonEnabledOld = false;
            startGameButtonEnabledNew = false;
            startGameButtonInteractableOld = false;
            startGameButtonInteractableNew = false;
            leaveLobbyButtonDownOld = false;
            leaveLobbyButtonDownNew = false;
            leaveLobbyButtonEnabledOld = false;
            leaveLobbyButtonEnabledNew = false;
            leaveLobbyButtonInteractableOld = false;
            leaveLobbyButtonInteractableNew = false;
            contractBoardAvailableOld = false;
            contractBoardAvailableNew = false;
            debriefingViewRootActiveNew = false;
            debriefingViewRootActiveAvailable = false;
            debriefingButtonReadyNew = false;
            mainMenuBoardActiveNew = false;
            gameControllerFlagF8Old = false;
            gameControllerFlagF8New = false;
            gameControllerFlagF9Old = false;
            gameControllerFlagF9New = false;
            shouldReset = false;
            suppressResetUntilNextStart = false;
            lastLevelController = IntPtr.Zero;
            lastKnownLocalPlayer = IntPtr.Zero;
            framesSinceLocalPlayerSeen = int.MaxValue;
            localPlayerMissingInContractFrames = 0;
            deathLeaveLikelySinceStart = false;
            localPlayerFirstPersonMissingNow = false;
            localPlayerDeadBodyPresentNow = false;
            localPlayerDeathEvidenceSeenSinceStart = false;

            Array.Clear(pcMenuBoolOld, 0, pcMenuBoolOld.Length);
            Array.Clear(pcMenuBoolNew, 0, pcMenuBoolNew.Length);

            for (int i = 0; i < PlayerBoolOffsets.Length; i++)
            {
                playerBoolOld[i] = false;
                playerBoolNew[i] = false;
            }

            for (int i = 0; i < FirstPersonBoolOffsets.Length; i++)
            {
                firstPersonBoolOld[i] = false;
                firstPersonBoolNew[i] = false;
            }
        }

        private bool MarkStart(string reason)
        {
            startedTimerBefore = true;
            startArmedForMapLoad = false;
            sawTruckKeySinceStart = false;
            truckLoadedStartEdge = false;
            sawTruckUnloadSignalSinceStart = false;
            sawTruckExitTriggerSignalSinceStart = false;
            sawTruckPresenceDropSinceStart = false;
            sawTruckPresenceReturnSinceStart = false;
            exitTriggerContainsLocalPlayerOld = false;
            exitTriggerContainsLocalPlayerNew = false;
            localPlayerInTruckListOld = false;
            localPlayerInTruckListNew = false;
            pendingResetAfterNonEndLeave = false;
            lobbyStableFrameCount = 0;
            shouldSplit = false;
            shouldReset = false;
            suppressResetUntilNextStart = false;
            loadRemovalState = LoadRemovalState.None;
            loadRemovalFirstPauseStartUtc = DateTime.MinValue;
            loadRemovalSecondPauseStartUtc = DateTime.MinValue;
            loadRemovalInLobbySinceUtc = DateTime.MinValue;
            loadRemovalLobbyReadyConsecutiveFrames = 0;
            loadRemovalFirstLoadingSawDebriefHidden = false;
            loadRemovalFirstLoadingRenderReleaseArmed = false;
            loadRemovalFirstLoadingRenderBaseline = 0;
            loadRemovalExpectDebrief = false;
            localPlayerMissingInContractFrames = 0;
            deathLeaveLikelySinceStart = false;
            localPlayerFirstPersonMissingNow = false;
            localPlayerDeadBodyPresentNow = false;
            localPlayerDeathEvidenceSeenSinceStart = false;
            logger?.Log(reason);
            return true;
        }

        private bool IsLobbyUiActive() =>
            // Only treat UI flags as "lobby-active" while we're actually out of contract.
            // Some menu pointers can remain valid during transitions and would otherwise
            // suppress legitimate contract-start edges.
            lastLevelController == IntPtr.Zero
            && (startGameButtonEnabledNew
                || startGameButtonInteractableNew
                || leaveLobbyButtonEnabledNew
                || leaveLobbyButtonInteractableNew
                || contractBoardAvailableNew);

        public bool AreResetsBlockedByMultiContract() => false;

        public bool IsLoadingScreenActive() =>
            pointersInitialized
            && settings != null
            && settings.EnableLoadTimeRemoval
            && hasSplitThisRun
            && (loadRemovalState == LoadRemovalState.FirstLoading || loadRemovalState == LoadRemovalState.SecondLoading);

        private void UpdateLoadRemovalState(IntPtr levelController, bool truckLoadedStartEdge, bool loadingActive)
        {
            if (settings == null || !settings.EnableLoadTimeRemoval || !hasSplitThisRun)
            {
                loadRemovalState = LoadRemovalState.None;
                loadRemovalFirstPauseStartUtc = DateTime.MinValue;
                loadRemovalSecondPauseStartUtc = DateTime.MinValue;
                loadRemovalInLobbySinceUtc = DateTime.MinValue;
                loadRemovalLobbyReadyConsecutiveFrames = 0;
                loadRemovalFirstLoadingSawDebriefHidden = false;
                loadRemovalFirstLoadingRenderReleaseArmed = false;
                loadRemovalFirstLoadingRenderBaseline = 0;
                loadRemovalExpectDebrief = false;
                return;
            }
            if (loadRemovalState == LoadRemovalState.None)
            {
                loadRemovalInLobbySinceUtc = DateTime.MinValue;
                loadRemovalFirstPauseStartUtc = DateTime.MinValue;
                loadRemovalLobbyReadyConsecutiveFrames = 0;
                loadRemovalFirstLoadingSawDebriefHidden = false;
                loadRemovalFirstLoadingRenderReleaseArmed = false;
                loadRemovalFirstLoadingRenderBaseline = 0;
                return;
            }
            if (loadRemovalState == LoadRemovalState.FirstLoading)
            {
                bool startButtonPressed = !startGameButtonDownOld && startGameButtonDownNew;

                // If Start was pressed while still in first-loading state, hand off
                // directly so load-removal cannot deadlock in this state.
                if (startButtonPressed)
                {
                    loadRemovalState = LoadRemovalState.SecondLoading;
                    loadRemovalSecondPauseStartUtc = DateTime.UtcNow;
                    loadRemovalInLobbySinceUtc = DateTime.MinValue;
                    logger?.Log("Load removal: first-load handoff via Start press");
                    return;
                }

                if (loadRemovalFirstPauseStartUtc == DateTime.MinValue)
                    loadRemovalFirstPauseStartUtc = DateTime.UtcNow;
                TimeSpan firstLoadingDuration = DateTime.UtcNow - loadRemovalFirstPauseStartUtc;

                if (debriefingViewVisibilityNew != UiContainerVisibleState)
                    loadRemovalFirstLoadingSawDebriefHidden = true;
                string firstLoadingInputKind = null;
                // Obsolete initialization-based unpause retained for reference only.
                // It fires before the player can act and must not resume game time.
                // bool contractStartedWhilePaused = gameControllerStartEdge
                //     && (truckLoadedStartEdge || cctvTruckReadyEdge);
                bool contractStartedWhilePaused =
                    firstLoadingDuration >= TimeSpan.FromSeconds(0.5)
                    && contractInputReady
                    && TryGetContractInputEdge(out firstLoadingInputKind);
                if (contractStartedWhilePaused)
                {
                    loadRemovalState = LoadRemovalState.None;
                    loadRemovalFirstPauseStartUtc = DateTime.MinValue;
                    loadRemovalLobbyReadyConsecutiveFrames = 0;
                    loadRemovalFirstLoadingSawDebriefHidden = false;
                    loadRemovalFirstLoadingRenderReleaseArmed = false;
                    loadRemovalFirstLoadingRenderBaseline = 0;
                    logger?.Log("Load removal: contract " + firstLoadingInputKind + " input -> unpause");
                    return;
                }

                // The Start button and LoadingController flag become ready while the
                // black loading overlay is still covering the lobby. The debrief view
                // reaches Doozy's final Visible state only when the post-contract UI
                // is actually being presented.
                bool debriefViewReady =
                    loadRemovalFirstLoadingSawDebriefHidden
                    && debriefingViewVisibilityNew == UiContainerVisibleState
                    && (!debriefingViewRootActiveAvailable || debriefingViewRootActiveNew)
                    && !loadingActive;
                bool summaryReady = (debriefingButtonReadyNew || debriefViewReady) && !loadingActive;
                bool mainMenuReady = mainMenuBoardActiveNew && !loadingActive;
                bool destinationReady = loadRemovalExpectDebrief ? summaryReady : mainMenuReady;
                bool visualLoadingOverlayGone =
                    (!loadingCanvasActiveAvailable || !loadingCanvasActiveNew)
                    && (!loadingFadeActiveAvailable || !loadingFadeActiveNew);

                bool visualOverlayStateCleared = destinationReady && visualLoadingOverlayGone;
                if (visualOverlayStateCleared
                    && renderedFrameCountAvailable
                    && !loadRemovalFirstLoadingRenderReleaseArmed)
                {
                    // Unity changes the loading objects before presenting the next
                    // frame. Wait for frames rendered after that change so the old
                    // black Initializing frame cannot release game time early.
                    loadRemovalFirstLoadingRenderReleaseArmed = true;
                    loadRemovalFirstLoadingRenderBaseline = renderedFrameCountNew;
                    LogDiagnostic("Load removal: loading overlay cleared internally; waiting for a presented lobby frame");
                }

                bool lobbyFramePresented =
                    loadRemovalFirstLoadingRenderReleaseArmed
                    && renderedFrameCountAvailable
                    && unchecked(renderedFrameCountNew - loadRemovalFirstLoadingRenderBaseline)
                        >= RenderedFramesAfterOverlayRequired;
                bool lobbyReady = visualOverlayStateCleared && lobbyFramePresented;
                if (lobbyReady)
                    loadRemovalLobbyReadyConsecutiveFrames++;
                else
                    loadRemovalLobbyReadyConsecutiveFrames = 0;

                bool hardTimeout = firstLoadingDuration >= TimeSpan.FromSeconds(25.0);

                if (loadRemovalLobbyReadyConsecutiveFrames >= 2 || hardTimeout)
                {
                    string firstLoadReleaseReason = hardTimeout
                        ? "hard-timeout"
                        : (loadRemovalExpectDebrief
                            ? "summary-visible-after-overlay"
                            : "main-menu-visible-after-overlay");

                    loadRemovalState = LoadRemovalState.InLobby;
                    loadRemovalInLobbySinceUtc = DateTime.UtcNow;
                    loadRemovalFirstPauseStartUtc = DateTime.MinValue;
                    loadRemovalLobbyReadyConsecutiveFrames = 0;
                    loadRemovalFirstLoadingSawDebriefHidden = false;
                    loadRemovalFirstLoadingRenderReleaseArmed = false;
                    loadRemovalFirstLoadingRenderBaseline = 0;
                    logger?.Log("Load removal: loading done -> lobby/board"
                        + " reason=" + firstLoadReleaseReason
                        + " durationMs=" + ((int)firstLoadingDuration.TotalMilliseconds));
                    if (hardTimeout)
                    {
                        logger?.Log("Load removal timeout state: expectSummary=" + loadRemovalExpectDebrief
                            + " debriefState=" + debriefingViewVisibilityNew
                            + " debriefRoot=" + debriefingViewRootActiveNew
                            + " debriefButton=" + debriefingButtonReadyNew
                            + " mainMenu=" + mainMenuBoardActiveNew
                            + " loading=" + loadingActive
                            + " canvas=" + loadingCanvasActiveNew
                            + " fade=" + loadingFadeActiveNew);
                    }
                }
                return;
            }
            if (loadRemovalState == LoadRemovalState.InLobby)
            {
                if (loadRemovalInLobbySinceUtc == DateTime.MinValue)
                    loadRemovalInLobbySinceUtc = DateTime.UtcNow;
                bool startButtonPressed = !startGameButtonDownOld && startGameButtonDownNew;
                bool gameControllerLoadEdge =
                    (!gameControllerFlagF8Old && gameControllerFlagF8New)
                    || (!gameControllerFlagF9Old && gameControllerFlagF9New);
                bool secondLoadDetected =
                    startButtonPressed
                    || gameControllerLoadEdge;
                if (secondLoadDetected)
                {
                    loadRemovalState = LoadRemovalState.SecondLoading;
                    loadRemovalSecondPauseStartUtc = DateTime.UtcNow;
                    loadRemovalInLobbySinceUtc = DateTime.MinValue;
                    logger?.Log("Load removal: contract load started -> pausing");
                }
                return;
            }
            if (loadRemovalState == LoadRemovalState.SecondLoading)
            {
                // Obsolete initialization-based unpause retained for reference only.
                // bool strictContractStartUnpause = inLevel && gameControllerStartEdge
                //     && (truckLoadedStartEdge || cctvTruckReadyEdge);
                string secondLoadingInputKind = null;
                bool playerStartedContract =
                    contractInputReady
                    && TryGetContractInputEdge(out secondLoadingInputKind);
                if (playerStartedContract)
                {
                    loadRemovalState = LoadRemovalState.None;
                    loadRemovalSecondPauseStartUtc = DateTime.MinValue;
                    logger?.Log("Load removal: contract " + secondLoadingInputKind + " input -> unpause");
                }
                else if (loadRemovalSecondPauseStartUtc != DateTime.MinValue
                    && (DateTime.UtcNow - loadRemovalSecondPauseStartUtc) >= LoadRemovalSecondPauseTimeout)
                {
                    loadRemovalState = LoadRemovalState.None;
                    loadRemovalSecondPauseStartUtc = DateTime.MinValue;
                    logger?.Log("Load removal: timeout -> unpause");
                }
            }
        }
        private bool HasControlStateEdge()
        {
            for (int i = 0; i < PlayerBoolOffsets.Length; i++)
            {
                if (playerBoolOld[i] != playerBoolNew[i])
                    return true;
            }

            for (int i = 0; i < FirstPersonBoolOffsets.Length; i++)
            {
                if (firstPersonBoolOld[i] != firstPersonBoolNew[i])
                    return true;
            }

            return false;
        }

        private bool HasUnfreezeEdge()
        {
            for (int i = 0; i < PlayerBoolOffsets.Length; i++)
            {
                if (playerBoolOld[i] != playerBoolNew[i])
                {
                    LogDiagnostic("Unfreeze candidate edge on player bool offset 0x" + PlayerBoolOffsets[i].ToString("X")
                             + " (" + playerBoolOld[i] + " -> " + playerBoolNew[i] + ")");
                    return true;
                }
            }

            for (int i = 0; i < FirstPersonBoolOffsets.Length; i++)
            {
                if (firstPersonBoolOld[i] != firstPersonBoolNew[i])
                {
                    LogDiagnostic("Unfreeze candidate edge on first-person bool offset 0x" + FirstPersonBoolOffsets[i].ToString("X")
                             + " (" + firstPersonBoolOld[i] + " -> " + firstPersonBoolNew[i] + ")");
                    return true;
                }
            }
            return false;
        }

        private bool HasMovementEdge()
        {
            const float threshold = 0.08f;
            bool oldActive = moveInputOld.HasMagnitude(threshold);
            bool newActive = moveInputNew.HasMagnitude(threshold);
            return !oldActive && newActive;
        }

        private bool TryGetContractInputEdge(out string inputKind)
        {
            if (HasMovementEdge())
            {
                inputKind = "movement";
                return true;
            }
            if (!interactInputOld && interactInputNew)
            {
                inputKind = "interaction";
                return true;
            }
            if (!journalOpenOld && journalOpenNew)
            {
                inputKind = "journal";
                return true;
            }
            if (!journalKeyOld && journalKeyNew)
            {
                inputKind = "journal";
                return true;
            }
            for (int i = 0; i < journalControllerStateNew.Length; i++)
            {
                if (!journalControllerStateOld[i] && journalControllerStateNew[i])
                {
                    inputKind = "journal";
                    return true;
                }
            }

            inputKind = null;
            return false;
        }

        private void TryInitPointers(bool force = false)
        {
            if (game == null)
                return;

            DetectBuildProfile(force);

            if (unsupportedBuild || activeBuildProfile == null)
            {
                StartDynamicLookup();
                return;
            }

            if (!force && DateTime.UtcNow < nextPointerInitAttempt)
                return;

            nextPointerInitAttempt = DateTime.UtcNow + PointerInitRetryDelay;

            try
            {
                bool wasInitialized = pointersInitialized;
                IntPtr oldLevelAddress = levelControllerStaticAddress;
                IntPtr oldMapAddress = mapControllerStaticAddress;
                IntPtr oldCctvAddress = cctvControllerStaticAddress;
                IntPtr oldLoadingAddress = loadingControllerStaticAddress;
                IntPtr oldMainManagerAddress = mainManagerStaticAddress;
                IntPtr oldGameControllerAddress = gameControllerStaticAddress;
                IntPtr oldConnectToServerAddress = connectToServerStaticAddress;

                IntPtr gameAssemblyBase = GetGameAssemblyBaseAddress();
                if (gameAssemblyBase == IntPtr.Zero)
                    return;

                if (renderedFrameCountAddress == IntPtr.Zero)
                    TryResolveRenderedFrameCountAddress();

                if (activeBuildProfile != null)
                {
                    levelControllerStaticAddress = ResolveSingletonPointerAddress(gameAssemblyBase, activeBuildProfile.LevelControllerTypeInfoRva, "LevelController");
                    mapControllerStaticAddress = ResolveSingletonPointerAddress(gameAssemblyBase, activeBuildProfile.MapControllerTypeInfoRva, "MapController");
                    cctvControllerStaticAddress = ResolveSingletonPointerAddress(gameAssemblyBase, activeBuildProfile.CCTVControllerTypeInfoRva, "CCTVController");
                    loadingControllerStaticAddress = ResolveSingletonPointerAddress(gameAssemblyBase, activeBuildProfile.LoadingControllerTypeInfoRva, "LoadingController");
                    // Optional pointer; do not spam logs if unavailable in current game context.
                    mainManagerStaticAddress = ResolveSingletonPointerAddress(gameAssemblyBase, activeBuildProfile.MainManagerTypeInfoRva, "MainManager", logNulls: false);
                    // Optional pointer used for additional game-state debug probes.
                    gameControllerStaticAddress = ResolveSingletonPointerAddress(gameAssemblyBase, activeBuildProfile.GameControllerTypeInfoRva, "GameController", logNulls: false);
                    // Optional pointer used to identify the top-level Singleplayer/Multiplayer board.
                    connectToServerStaticAddress = ResolveSingletonPointerAddress(gameAssemblyBase, activeBuildProfile.ConnectToServerTypeInfoRva, "ConnectToServer", logNulls: false);
                }

                // Level and map pointers are required; others are optional.
                pointersInitialized = levelControllerStaticAddress != IntPtr.Zero
                                   && mapControllerStaticAddress != IntPtr.Zero;

                bool pointerSetChanged =
                    oldLevelAddress != levelControllerStaticAddress
                    || oldMapAddress != mapControllerStaticAddress
                    || oldCctvAddress != cctvControllerStaticAddress
                    || oldLoadingAddress != loadingControllerStaticAddress
                    || oldMainManagerAddress != mainManagerStaticAddress
                    || oldGameControllerAddress != gameControllerStaticAddress
                    || oldConnectToServerAddress != connectToServerStaticAddress;

                if (pointersInitialized && (!wasInitialized || pointerSetChanged))
                {
                    logger?.Log("Pointers initialized for game version " + activeBuildProfile.GameVersion);
                    LogDiagnostic("  LevelController singleton ptr addr: 0x" + levelControllerStaticAddress.ToString("X"));
                    LogDiagnostic("  MapController singleton ptr addr:   0x" + mapControllerStaticAddress.ToString("X"));
                    LogDiagnostic("  CCTVController singleton ptr addr:  0x" + cctvControllerStaticAddress.ToString("X"));
                    LogDiagnostic("  LoadingController singleton ptr addr: 0x" + loadingControllerStaticAddress.ToString("X"));
                    LogDiagnostic("  MainManager singleton ptr addr: 0x" + mainManagerStaticAddress.ToString("X"));
                    LogDiagnostic("  GameController singleton ptr addr: 0x" + gameControllerStaticAddress.ToString("X"));
                    LogDiagnostic("  ConnectToServer singleton ptr addr: 0x" + connectToServerStaticAddress.ToString("X"));
                }
            }
            catch (Exception ex)
            {
                logger?.Log("Pointer initialization failed: " + ex.Message);
            }
        }

        private void LogDiagnostic(string message)
        {
            if (EnableVerboseDiagnosticLogging)
                logger?.Log(message);
        }

        private void DetectBuildProfile(bool force = false)
        {
            if (game == null)
                return;

            string gameAssemblyPath = GetGameAssemblyFilePath();
            if (string.IsNullOrWhiteSpace(gameAssemblyPath))
                return;

            if (!force
                && buildDetectionComplete
                && string.Equals(activeGameAssemblyPath, gameAssemblyPath, StringComparison.OrdinalIgnoreCase))
            {
                return;
            }

            try
            {
                string hash = ComputeFileSha256(gameAssemblyPath);
                if (!force
                    && string.Equals(activeGameAssemblyPath, gameAssemblyPath, StringComparison.OrdinalIgnoreCase)
                    && string.Equals(activeGameAssemblySha256, hash, StringComparison.OrdinalIgnoreCase))
                {
                    return;
                }

                activeGameAssemblyPath = gameAssemblyPath;
                activeGameAssemblySha256 = hash;
                activeBuildProfile = PhasmophobiaBuildProfiles.FindByGameAssemblySha256(hash);
                buildDetectionComplete = true;
                unsupportedBuild = activeBuildProfile == null;

                if (activeBuildProfile != null)
                {
                    string detectedVersion = activeBuildProfile.GameVersion;
                    logger?.Log("Detected game version: " + detectedVersion);
                    logger?.Log("Using game data for version: " + detectedVersion);
                    logger?.Log("GameAssembly SHA256: " + hash);
                    OnVersionDetected?.Invoke(detectedVersion);
                    return;
                }

                pointersInitialized = false;
                logger?.Log("Unknown Phasmophobia build detected. Autosplitter remains disabled while compatibility is checked safely in the background.");
                logger?.Log("GameAssembly SHA256: " + hash);
                OnUnsupportedBuildWarning?.Invoke(hash);
                OnVersionDetected?.Invoke("Compatibility Check");
            }
            catch (Exception ex)
            {
                logger?.Log("Failed to detect game version: " + ex.Message);
            }
        }

        private void StartDynamicLookup()
        {
            if (game == null || !unsupportedBuild || dynamicLookupAttempted)
                return;

            // Do not consume the single compatibility attempt while IL2CPP is still loading.
            if (GetGameAssemblyBaseAddress() == IntPtr.Zero)
                return;

            dynamicLookupAttempted = true;
            int generation = processGeneration;
            int processId = game.Process.Id;
            string assemblyHash = activeGameAssemblySha256;
            ProcessWrapper wrapper = game;

            logger?.Log("Compatibility lookup started in background; LiveSplit will not be blocked.");
            dynamicLookupTask = Task.Run(() =>
            {
                try
                {
                    bool success = PhasmophobiaDynamicIl2CppResolver.TryResolveSingletonStaticBases(
                        wrapper,
                        new[] { "LevelController", "MapController", "CCTVController", "LoadingController", "MainManager", "GameController" },
                        null,
                        out Dictionary<string, IntPtr> staticBases,
                        out string diagnostic,
                        DynamicLookupTimeoutMs);

                    return new DynamicLookupResult(generation, processId, assemblyHash, success, staticBases, diagnostic);
                }
                catch (Exception ex)
                {
                    return new DynamicLookupResult(generation, processId, assemblyHash, false, null, ex.Message);
                }
            });
        }

        private void PollDynamicLookup()
        {
            if (game == null || !unsupportedBuild)
                return;

            if (!dynamicLookupAttempted)
                StartDynamicLookup();

            if (dynamicLookupCandidate == null && dynamicLookupTask != null && dynamicLookupTask.IsCompleted)
            {
                DynamicLookupResult result;
                try
                {
                    result = dynamicLookupTask.GetAwaiter().GetResult();
                }
                catch (Exception ex)
                {
                    result = new DynamicLookupResult(processGeneration, game.Process.Id, activeGameAssemblySha256, false, null, ex.Message);
                }
                dynamicLookupTask = null;

                if (!IsCurrentDynamicResult(result))
                    return;

                if (!result.Success || !result.HasAllRequiredControllers)
                {
                    string details = result.DescribeFailure();
                    logger?.Log("Compatibility lookup failed safely: " + details
                        + " Autosplitter remains disabled for this game process.");
                    OnCompatibilityResult?.Invoke(false, details);
                    return;
                }

                dynamicLookupCandidate = result;
                dynamicValidationDeadlineUtc = DateTime.UtcNow + DynamicValidationTimeout;
                dynamicValidationFrames = 0;
                logger?.Log("Compatibility classes found; validating the current memory layout before enabling automation.");
            }

            if (dynamicLookupCandidate == null)
                return;

            if (!IsCurrentDynamicResult(dynamicLookupCandidate))
            {
                dynamicLookupCandidate = null;
                return;
            }

            if (DateTime.UtcNow >= dynamicValidationDeadlineUtc)
            {
                dynamicLookupCandidate = null;
                dynamicValidationFrames = 0;
                logger?.Log("Compatibility validation timed out safely. Autosplitter remains disabled for this game process.");
                OnCompatibilityResult?.Invoke(false,
                    "Controller classes were found, but neither a stable lobby nor contract memory graph could be validated within "
                    + (int)DynamicValidationTimeout.TotalSeconds + " seconds.");
                return;
            }

            dynamicValidationFrames = ValidateDynamicLayout(dynamicLookupCandidate)
                ? dynamicValidationFrames + 1
                : 0;

            if (dynamicValidationFrames >= DynamicValidationFramesRequired)
                ActivateDynamicPointers(dynamicLookupCandidate);
        }

        private bool IsCurrentDynamicResult(DynamicLookupResult result)
        {
            return result != null
                && result.Generation == processGeneration
                && game != null
                && !game.Process.HasExited
                && result.ProcessId == game.Process.Id
                && string.Equals(result.AssemblyHash, activeGameAssemblySha256, StringComparison.OrdinalIgnoreCase);
        }

        private bool ValidateDynamicLayout(DynamicLookupResult result)
        {
            try
            {
                IntPtr mainManager = ReadDynamicSingleton(result, "MainManager");
                if (mainManager != IntPtr.Zero)
                {
                    IntPtr serverManager = game.Read<IntPtr>(mainManager + MainManagerServerManagerOffset);
                    IntPtr levelSelectionManager = game.Read<IntPtr>(mainManager + MainManagerLevelSelectionManagerOffset);
                    IntPtr leaveButton = serverManager == IntPtr.Zero
                        ? IntPtr.Zero
                        : game.Read<IntPtr>(serverManager + ActiveMemoryLayout.ServerManagerLeaveButtonOffset);
                    IntPtr startButton = serverManager == IntPtr.Zero
                        ? IntPtr.Zero
                        : game.Read<IntPtr>(serverManager + ActiveMemoryLayout.ServerManagerStartGameButtonOffset);

                    if (serverManager != IntPtr.Zero
                        && levelSelectionManager != IntPtr.Zero
                        && leaveButton != IntPtr.Zero
                        && startButton != IntPtr.Zero)
                    {
                        return true;
                    }
                }

                IntPtr levelController = ReadDynamicSingleton(result, "LevelController");
                IntPtr mapController = ReadDynamicSingleton(result, "MapController");
                IntPtr loadingController = ReadDynamicSingleton(result, "LoadingController");
                if (levelController == IntPtr.Zero || mapController == IntPtr.Zero || loadingController == IntPtr.Zero)
                    return false;

                IntPtr levelAreas = game.Read<IntPtr>(levelController + PhasmophobiaBuildProfiles.CurrentLayout.LevelAreasArrayOffset);
                int levelAreaCount = levelAreas == IntPtr.Zero ? 0 : game.Read<int>(levelAreas + ArrayLengthOffset);
                IntPtr players = game.Read<IntPtr>(mapController + PhasmophobiaBuildProfiles.CurrentLayout.MapControllerPlayersListOffset);
                int playerCount = players == IntPtr.Zero ? -1 : game.Read<int>(players + ListSizeOffset);

                return levelAreaCount > 0
                    && levelAreaCount <= MaxLevelAreaCount
                    && playerCount >= 0
                    && playerCount <= MaxPlayerListCount;
            }
            catch
            {
                return false;
            }
        }

        private IntPtr ReadDynamicSingleton(DynamicLookupResult result, string className)
        {
            return result.StaticBases.TryGetValue(className, out IntPtr staticBase) && staticBase != IntPtr.Zero
                ? game.Read<IntPtr>(staticBase + SingletonStaticFieldOffset)
                : IntPtr.Zero;
        }

        private void ActivateDynamicPointers(DynamicLookupResult result)
        {
            levelControllerStaticAddress = result.StaticBases["LevelController"] + SingletonStaticFieldOffset;
            mapControllerStaticAddress = result.StaticBases["MapController"] + SingletonStaticFieldOffset;
            cctvControllerStaticAddress = result.StaticBases["CCTVController"] + SingletonStaticFieldOffset;
            loadingControllerStaticAddress = result.StaticBases["LoadingController"] + SingletonStaticFieldOffset;
            mainManagerStaticAddress = result.StaticBases["MainManager"] + SingletonStaticFieldOffset;
            gameControllerStaticAddress = result.StaticBases["GameController"] + SingletonStaticFieldOffset;
            if (renderedFrameCountAddress == IntPtr.Zero)
                TryResolveRenderedFrameCountAddress();
            pointersInitialized = true;
            unsupportedBuild = false;
            dynamicLookupCandidate = null;
            dynamicValidationFrames = 0;
            logger?.Log("Compatibility validation passed. Autosplitter enabled using the latest known memory layout.");
            OnVersionDetected?.Invoke("Compatible Unknown Build");
            OnCompatibilityResult?.Invoke(true,
                "The required controller classes and current memory layout were validated. Automation has been enabled for this process.");
        }

        private sealed class DynamicLookupResult
        {
            private static readonly string[] RequiredControllers =
            {
                "LevelController", "MapController", "CCTVController",
                "LoadingController", "MainManager", "GameController"
            };

            public DynamicLookupResult(
                int generation,
                int processId,
                string assemblyHash,
                bool success,
                Dictionary<string, IntPtr> staticBases,
                string error)
            {
                Generation = generation;
                ProcessId = processId;
                AssemblyHash = assemblyHash;
                Success = success;
                StaticBases = staticBases ?? new Dictionary<string, IntPtr>(StringComparer.Ordinal);
                Error = error;
            }

            public int Generation { get; }
            public int ProcessId { get; }
            public string AssemblyHash { get; }
            public bool Success { get; }
            public Dictionary<string, IntPtr> StaticBases { get; }
            public string Error { get; }

            public bool HasAllRequiredControllers
            {
                get
                {
                    foreach (string className in RequiredControllers)
                    {
                        if (!StaticBases.TryGetValue(className, out IntPtr address) || address == IntPtr.Zero)
                            return false;
                    }
                    return true;
                }
            }

            public string DescribeFailure()
            {
                var missing = RequiredControllers
                    .Where(className => !StaticBases.TryGetValue(className, out IntPtr address) || address == IntPtr.Zero)
                    .ToArray();
                string missingText = missing.Length == 0
                    ? null
                    : "Missing controller classes: " + string.Join(", ", missing) + ".";

                if (string.IsNullOrWhiteSpace(Error))
                    return missingText ?? "No usable IL2CPP controller addresses were returned.";
                if (string.IsNullOrWhiteSpace(missingText))
                    return Error;
                return missingText + " " + Error;
            }
        }

        private IntPtr GetGameAssemblyBaseAddress()
        {
            var module = game.Process.Modules().FirstOrDefault(m =>
                m.ModuleName.Equals("GameAssembly.dll", StringComparison.OrdinalIgnoreCase));

            if (module == null)
            {
                LogDiagnostic("GameAssembly.dll module not found yet");
                return IntPtr.Zero;
            }

            return module.BaseAddress;
        }

        private void TryResolveRenderedFrameCountAddress()
        {
            try
            {
                var unityPlayer = game.Process.Modules().FirstOrDefault(m =>
                    m.ModuleName.Equals("UnityPlayer.dll", StringComparison.OrdinalIgnoreCase));
                if (unityPlayer == null)
                    return;

                // Unity's adjacent frameCount/renderedFrameCount accessors. Resolving
                // this native singleton dynamically avoids a UnityPlayer build RVA.
                const string signature =
                    "48 8B 05 ?? ?? ?? ?? 8B 80 C8 00 00 00 C3 CC CC "
                    + "48 8B 05 ?? ?? ?? ?? 8B 80 D0 00 00 00 C3";
                int scanSize = Math.Min(unityPlayer.ModuleMemorySize, 8 * 1024 * 1024);
                var scanner = new SignatureScanner(game, unityPlayer.BaseAddress, scanSize);
                IntPtr accessor = scanner.Scan(new ScanTarget(0, signature));
                if (accessor == IntPtr.Zero)
                    return;

                int relativeOffset = game.Read<int>(accessor + 3);
                IntPtr timeManagerSlot = accessor + 7 + relativeOffset;
                IntPtr timeManager = game.Read<IntPtr>(timeManagerSlot);
                if (timeManager == IntPtr.Zero)
                    return;

                int frameCount = game.Read<int>(timeManager + UnityTimeFrameCountOffset);
                int renderedFrameCount = game.Read<int>(timeManager + UnityTimeRenderedFrameCountOffset);
                if (frameCount < 0 || renderedFrameCount < 0 || renderedFrameCount > frameCount + 1)
                    return;

                renderedFrameCountAddress = timeManager + UnityTimeRenderedFrameCountOffset;
                LogDiagnostic("Rendered-frame load guard initialized");
            }
            catch (Exception ex)
            {
                LogDiagnostic("Rendered-frame load guard unavailable: " + ex.Message);
            }
        }

        private string GetGameAssemblyFilePath()
        {
            try
            {
                var module = game.Process.Modules().FirstOrDefault(m =>
                    m.ModuleName.Equals("GameAssembly.dll", StringComparison.OrdinalIgnoreCase));

                if (module != null && !string.IsNullOrWhiteSpace(module.FileName))
                    return module.FileName;
            }
            catch
            {
            }

            try
            {
                string exePath = game.Process.MainModule?.FileName;
                if (string.IsNullOrWhiteSpace(exePath))
                    return null;

                string candidate = Path.Combine(Path.GetDirectoryName(exePath) ?? string.Empty, "GameAssembly.dll");
                if (File.Exists(candidate))
                    return candidate;
            }
            catch
            {
            }

            return null;
        }

        private static string ComputeFileSha256(string filePath)
        {
            using (var stream = File.OpenRead(filePath))
            using (var sha256 = SHA256.Create())
            {
                byte[] hash = sha256.ComputeHash(stream);
                return BitConverter.ToString(hash).Replace("-", string.Empty);
            }
        }

        private IntPtr ResolveSingletonPointerAddress(IntPtr gameAssemblyBase, int typeInfoRva, string label, bool logNulls = true)
        {
            if (typeInfoRva <= 0)
                return IntPtr.Zero;

            IntPtr typeInfoAddress = gameAssemblyBase + typeInfoRva;
            IntPtr klass = game.Read<IntPtr>(typeInfoAddress);
            if (klass == IntPtr.Zero)
            {
                if (logNulls)
                    LogDiagnostic(label + " class pointer is null at 0x" + typeInfoAddress.ToString("X"));
                return IntPtr.Zero;
            }

            IntPtr staticFields = game.Read<IntPtr>(klass + Il2CppClassStaticFieldsOffset);
            if (staticFields == IntPtr.Zero)
            {
                if (logNulls)
                    LogDiagnostic(label + " static fields pointer is null");
                return IntPtr.Zero;
            }

            return staticFields + SingletonStaticFieldOffset;
        }

        private IntPtr ReadSingletonInstance(IntPtr staticAddress)
        {
            if (staticAddress == IntPtr.Zero || game == null)
                return IntPtr.Zero;
            return game.Read<IntPtr>(staticAddress);
        }

        private bool ReadSelectablePointerDown(IntPtr selectablePointer)
        {
            if (selectablePointer == IntPtr.Zero || game == null)
                return false;

            return game.Read<bool>(selectablePointer + SelectableIsPointerDownOffset);
        }

        private bool ReadSelectableInteractable(IntPtr selectablePointer)
        {
            if (selectablePointer == IntPtr.Zero || game == null)
                return false;

            return game.Read<bool>(selectablePointer + SelectableInteractableOffset);
        }

        private bool ReadSelectableEnableCalled(IntPtr selectablePointer)
        {
            if (selectablePointer == IntPtr.Zero || game == null)
                return false;

            return game.Read<bool>(selectablePointer + SelectableEnableCalledOffset);
        }

        private int ReadUiContainerVisibility(IntPtr viewPointer)
        {
            if (viewPointer == IntPtr.Zero || game == null)
                return -1;

            int state = game.Read<int>(viewPointer + UiContainerVisibilityStateOffset);
            return state >= 0 && state <= 3 ? state : -1;
        }

        private bool ReadGameObjectActiveSelf(IntPtr gameObjectPointer, out bool available)
        {
            available = false;
            if (gameObjectPointer == IntPtr.Zero || game == null)
                return false;

            IntPtr nativeObject = game.Read<IntPtr>(gameObjectPointer + UnityObjectCachedPtrOffset);
            if (nativeObject == IntPtr.Zero)
                return false;

            available = true;
            return game.Read<bool>(nativeObject + NativeGameObjectActiveSelfOffset);
        }

        private bool IsAnyGameObjectActiveInArray(IntPtr arrayPointer, int maximumLength)
        {
            if (arrayPointer == IntPtr.Zero || game == null)
                return false;

            int length = game.Read<int>(arrayPointer + ArrayLengthOffset);
            if (length <= 0 || length > maximumLength)
                return false;

            IntPtr firstElement = arrayPointer + ArrayDataOffset;
            for (int i = 0; i < length; i++)
            {
                IntPtr gameObject = game.Read<IntPtr>(firstElement + (i * game.PointerSize));
                if (ReadGameObjectActiveSelf(gameObject, out bool available) && available)
                    return true;
            }
            return false;
        }

        private IntPtr ReadLocalPlayerFromList(IntPtr listPointer)
        {
            if (listPointer == IntPtr.Zero)
                return IntPtr.Zero;

            int size = game.Read<int>(listPointer + ListSizeOffset);
            if (size <= 0 || size > MaxPlayerListCount)
                return IntPtr.Zero;

            IntPtr itemsArray = game.Read<IntPtr>(listPointer + ListItemsOffset);
            if (itemsArray == IntPtr.Zero)
                return IntPtr.Zero;

            IntPtr firstNonNullPlayer = IntPtr.Zero;
            IntPtr firstElement = itemsArray + ArrayDataOffset;
            for (int i = 0; i < size; i++)
            {
                IntPtr player = game.Read<IntPtr>(firstElement + (i * game.PointerSize));
                if (player == IntPtr.Zero)
                    continue;

                if (firstNonNullPlayer == IntPtr.Zero)
                    firstNonNullPlayer = player;

                IntPtr photonView = game.Read<IntPtr>(player + PlayerPhotonViewOffset);
                if (photonView == IntPtr.Zero)
                    continue;

                bool isMine = game.Read<bool>(photonView + PhotonViewIsMineOffset);
                if (isMine)
                    return player;
            }

            return firstNonNullPlayer;
        }

        private bool ReadAnyExitLevelTruckUnloadFlag(IntPtr levelController, out bool hasExitLevel)
        {
            hasExitLevel = false;
            if (levelController == IntPtr.Zero)
                return false;

            IntPtr levelAreasArray = game.Read<IntPtr>(levelController + ActiveMemoryLayout.LevelAreasArrayOffset);
            if (levelAreasArray == IntPtr.Zero)
                return false;

            int areaCount = game.Read<int>(levelAreasArray + ArrayLengthOffset);
            if (areaCount <= 0 || areaCount > MaxLevelAreaCount)
                return false;

            IntPtr firstElement = levelAreasArray + ArrayDataOffset;
            bool anyExitFlagTrue = false;
            for (int i = 0; i < areaCount; i++)
            {
                IntPtr levelArea = game.Read<IntPtr>(firstElement + (i * game.PointerSize));
                if (levelArea == IntPtr.Zero)
                    continue;

                IntPtr exitLevel = game.Read<IntPtr>(levelArea + LevelAreaExitLevelOffset);
                if (exitLevel != IntPtr.Zero)
                {
                    hasExitLevel = true;
                    if (game.Read<bool>(exitLevel + ExitLevelTruckUnloadFlagOffset))
                        anyExitFlagTrue = true;
                }
            }

            return anyExitFlagTrue;
        }

        private bool ReadAnyExitTriggerHasPlayers(IntPtr levelController, out bool hasExitTrigger)
        {
            hasExitTrigger = false;
            if (levelController == IntPtr.Zero)
                return false;

            IntPtr levelAreasArray = game.Read<IntPtr>(levelController + ActiveMemoryLayout.LevelAreasArrayOffset);
            if (levelAreasArray == IntPtr.Zero)
                return false;

            int areaCount = game.Read<int>(levelAreasArray + ArrayLengthOffset);
            if (areaCount <= 0 || areaCount > MaxLevelAreaCount)
                return false;

            IntPtr firstElement = levelAreasArray + ArrayDataOffset;
            for (int i = 0; i < areaCount; i++)
            {
                IntPtr levelArea = game.Read<IntPtr>(firstElement + (i * game.PointerSize));
                if (levelArea == IntPtr.Zero)
                    continue;

                IntPtr exitLevel = game.Read<IntPtr>(levelArea + LevelAreaExitLevelOffset);
                if (exitLevel == IntPtr.Zero)
                    continue;

                IntPtr trigger = game.Read<IntPtr>(exitLevel + ExitLevelTriggerOffset);
                if (trigger == IntPtr.Zero)
                    continue;

                hasExitTrigger = true;
                IntPtr playersList = game.Read<IntPtr>(trigger + ExitLevelTriggerPlayersListOffset);
                if (playersList == IntPtr.Zero)
                    continue;

                int size = game.Read<int>(playersList + ListSizeOffset);
                if (size > 0 && size <= MaxTriggerPlayersCount)
                    return true;
            }

            return false;
        }

        private bool ReadAnyExitTriggerContainsLocalPlayer(IntPtr levelController, IntPtr localPlayer, out bool hasExitTrigger)
        {
            hasExitTrigger = false;
            if (levelController == IntPtr.Zero)
                return false;

            IntPtr levelAreasArray = game.Read<IntPtr>(levelController + ActiveMemoryLayout.LevelAreasArrayOffset);
            if (levelAreasArray == IntPtr.Zero)
                return false;

            int areaCount = game.Read<int>(levelAreasArray + ArrayLengthOffset);
            if (areaCount <= 0 || areaCount > MaxLevelAreaCount)
                return false;

            IntPtr firstElement = levelAreasArray + ArrayDataOffset;
            for (int i = 0; i < areaCount; i++)
            {
                IntPtr levelArea = game.Read<IntPtr>(firstElement + (i * game.PointerSize));
                if (levelArea == IntPtr.Zero)
                    continue;

                IntPtr exitLevel = game.Read<IntPtr>(levelArea + LevelAreaExitLevelOffset);
                if (exitLevel == IntPtr.Zero)
                    continue;

                IntPtr trigger = game.Read<IntPtr>(exitLevel + ExitLevelTriggerOffset);
                if (trigger == IntPtr.Zero)
                    continue;

                hasExitTrigger = true;
                IntPtr playersList = game.Read<IntPtr>(trigger + ExitLevelTriggerPlayersListOffset);
                if (playersList == IntPtr.Zero)
                    continue;

                int size = game.Read<int>(playersList + ListSizeOffset);
                if (size <= 0 || size > MaxTriggerPlayersCount)
                    continue;

                IntPtr itemsArray = game.Read<IntPtr>(playersList + ListItemsOffset);
                if (itemsArray == IntPtr.Zero)
                    continue;

                IntPtr firstItem = itemsArray + ArrayDataOffset;
                for (int p = 0; p < size; p++)
                {
                    IntPtr playerPtr = game.Read<IntPtr>(firstItem + (p * game.PointerSize));
                    if (playerPtr == IntPtr.Zero)
                        continue;

                    if (localPlayer != IntPtr.Zero && playerPtr == localPlayer)
                        return true;

                    IntPtr photonView = game.Read<IntPtr>(playerPtr + PlayerPhotonViewOffset);
                    if (photonView == IntPtr.Zero)
                        continue;

                    if (game.Read<bool>(photonView + PhotonViewIsMineOffset))
                        return true;
                }
            }

            return false;
        }

        private bool ReadListContainsLocalPlayer(IntPtr listPointer, IntPtr localPlayer, out bool hasList)
        {
            hasList = listPointer != IntPtr.Zero;
            if (listPointer == IntPtr.Zero)
                return false;

            int size = game.Read<int>(listPointer + ListSizeOffset);
            if (size <= 0 || size > MaxTriggerPlayersCount)
                return false;

            IntPtr itemsArray = game.Read<IntPtr>(listPointer + ListItemsOffset);
            if (itemsArray == IntPtr.Zero)
                return false;

            IntPtr firstItem = itemsArray + ArrayDataOffset;
            for (int i = 0; i < size; i++)
            {
                IntPtr playerPtr = game.Read<IntPtr>(firstItem + (i * game.PointerSize));
                if (playerPtr == IntPtr.Zero)
                    continue;

                if (localPlayer != IntPtr.Zero && playerPtr == localPlayer)
                    return true;

                IntPtr photonView = game.Read<IntPtr>(playerPtr + PlayerPhotonViewOffset);
                if (photonView == IntPtr.Zero)
                    continue;

                if (game.Read<bool>(photonView + PhotonViewIsMineOffset))
                    return true;
            }

            return false;
        }

        public bool ShouldStartForRestartLoop()
        {
            if (!pointersInitialized || !sawLoadingIntoMap || !startedTimerBefore || !startArmedForMapLoad)
                return false;

            if (IsLobbyUiActive())
                return false;

            if (!contractInputReady || !TryGetContractInputEdge(out string inputKind))
                return false;

            // Obsolete initialization-based restart retained for reference only.
            // if (!restartLoopStartSignal)
            //     return false;
            // restartLoopStartSignal = false;

            // Consume once per input edge so component-side reset/start orchestration
            // cannot retrigger while the same input remains held.
            startArmedForMapLoad = false;
            truckLoadedStartEdge = false;
            sawTruckPresenceDropSinceStart = false;
            sawTruckPresenceReturnSinceStart = false;

            logger?.Log("Start candidate: first " + inputKind + " input after contract load");
            return true;
        }

        private void UpdateSignals()
        {
            IntPtr levelController = ReadSingletonInstance(levelControllerStaticAddress);
            IntPtr mapController = ReadSingletonInstance(mapControllerStaticAddress);
            IntPtr cctvController = ReadSingletonInstance(cctvControllerStaticAddress);
            IntPtr loadingController = ReadSingletonInstance(loadingControllerStaticAddress);
            bool wasInContract = lastLevelController != IntPtr.Zero;
            bool levelLoadedNow = lastLevelController == IntPtr.Zero && levelController != IntPtr.Zero;

            IntPtr keyPointer = IntPtr.Zero;
            if (levelController != IntPtr.Zero)
            {
                keyPointer = game.Read<IntPtr>(levelController + ActiveMemoryLayout.LevelControllerKeyOffset);
            }

            if (levelLoadedNow)
            {
                sawLoadingIntoMap = true;
                startArmedForMapLoad = true;
                playerSignalPrimed = false;
                truckLoadedStartEdge = false;
            }

            keySpawnedOld = keySpawnedNew;
            keySpawnedNew = keyPointer != IntPtr.Zero;
            bool keySpawnedEdge = keySpawnedNew && !keySpawnedOld;
            if (keySpawnedEdge && levelController != IntPtr.Zero)
            {
                // Fallback for cases where level controller does not drop to null between contracts.
                sawLoadingIntoMap = true;
                startArmedForMapLoad = true;
            }

            if (levelController != IntPtr.Zero)
                sawLoadingIntoMap = true;

            IntPtr localPlayer = IntPtr.Zero;
            if (mapController != IntPtr.Zero)
            {
                IntPtr mapPlayersList = game.Read<IntPtr>(mapController + ActiveMemoryLayout.MapControllerPlayersListOffset);
                localPlayer = ReadLocalPlayerFromList(mapPlayersList);
            }

            IntPtr cctvPlayersList = IntPtr.Zero;
            if (localPlayer == IntPtr.Zero && cctvController != IntPtr.Zero)
            {
                cctvPlayersList = game.Read<IntPtr>(cctvController + ActiveMemoryLayout.CctvTruckPlayersListOffset);
                localPlayer = ReadLocalPlayerFromList(cctvPlayersList);
            }
            else if (cctvController != IntPtr.Zero)
            {
                cctvPlayersList = game.Read<IntPtr>(cctvController + ActiveMemoryLayout.CctvTruckPlayersListOffset);
            }

            if (localPlayer != IntPtr.Zero)
            {
                lastKnownLocalPlayer = localPlayer;
                framesSinceLocalPlayerSeen = 0;
            }
            else
            {
                if (framesSinceLocalPlayerSeen < int.MaxValue - 1)
                    framesSinceLocalPlayerSeen++;
                if (framesSinceLocalPlayerSeen > 600)
                    lastKnownLocalPlayer = IntPtr.Zero;
            }

            if (localPlayer == IntPtr.Zero)
            {
                playerSignalPrimed = false;
                AdvancePlayerSignalsWithoutChanges();
                localPlayerFirstPersonMissingNow = false;
                localPlayerDeadBodyPresentNow = false;
            }
            else if (!playerSignalPrimed)
            {
                PrimePlayerSignals(localPlayer);
                playerSignalPrimed = true;
                localPlayerFirstPersonMissingNow = ReadFirstPersonController(localPlayer) == IntPtr.Zero;
                localPlayerDeadBodyPresentNow = game.Read<IntPtr>(localPlayer + ActiveMemoryLayout.PlayerDeadPlayerOffset) != IntPtr.Zero;
            }
            else
            {
                UpdatePlayerSignals(localPlayer);
                localPlayerFirstPersonMissingNow = ReadFirstPersonController(localPlayer) == IntPtr.Zero;
                localPlayerDeadBodyPresentNow = game.Read<IntPtr>(localPlayer + ActiveMemoryLayout.PlayerDeadPlayerOffset) != IntPtr.Zero;
            }

            loadingFlagOld = loadingFlagNew;
            loadingCanvasActiveOld = loadingCanvasActiveNew;
            loadingFadeActiveOld = loadingFadeActiveNew;
            renderedFrameCountAvailable = renderedFrameCountAddress != IntPtr.Zero;
            if (renderedFrameCountAvailable)
                renderedFrameCountNew = game.Read<int>(renderedFrameCountAddress);
            loadingFlagNew = false;
            loadingSignalAvailable = loadingController != IntPtr.Zero;
            loadingCanvasActiveNew = false;
            loadingCanvasActiveAvailable = false;
            loadingFadeActiveNew = false;
            loadingFadeActiveAvailable = false;
            if (loadingSignalAvailable)
            {
                loadingFlagNew = game.Read<bool>(loadingController + 0x30); // LoadingController loading flag candidate
                IntPtr loadingCanvas = game.Read<IntPtr>(loadingController + LoadingControllerPcLoadingCanvasOffset);
                IntPtr loadingFade = game.Read<IntPtr>(loadingController + LoadingControllerPcLoadingFadeOffset);
                loadingCanvasActiveNew = ReadGameObjectActiveSelf(loadingCanvas, out loadingCanvasActiveAvailable);
                loadingFadeActiveNew = ReadGameObjectActiveSelf(loadingFade, out loadingFadeActiveAvailable);
            }

            IntPtr firstPersonControllerForInput = localPlayer == IntPtr.Zero
                ? IntPtr.Zero
                : ReadFirstPersonController(localPlayer);
            contractInputReady =
                levelController != IntPtr.Zero
                && localPlayer != IntPtr.Zero
                && firstPersonControllerForInput != IntPtr.Zero
                && playerSignalPrimed
                && (!loadingSignalAvailable || !loadingFlagNew)
                && (!loadingFadeActiveAvailable || !loadingFadeActiveNew);

            if (loadingCanvasActiveOld != loadingCanvasActiveNew)
                LogDiagnostic("Loading canvas active edge (" + loadingCanvasActiveOld + " -> " + loadingCanvasActiveNew + ")");
            if (loadingFadeActiveOld != loadingFadeActiveNew)
                logger?.Log("Loading fade active edge (" + loadingFadeActiveOld + " -> " + loadingFadeActiveNew + ")");

            startGameButtonDownOld = startGameButtonDownNew;
            leaveLobbyButtonDownOld = leaveLobbyButtonDownNew;
            startGameButtonEnabledOld = startGameButtonEnabledNew;
            leaveLobbyButtonEnabledOld = leaveLobbyButtonEnabledNew;
            startGameButtonInteractableOld = startGameButtonInteractableNew;
            leaveLobbyButtonInteractableOld = leaveLobbyButtonInteractableNew;
            contractBoardAvailableOld = contractBoardAvailableNew;
            debriefingViewVisibilityOld = debriefingViewVisibilityNew;
            gameControllerFlagF8Old = gameControllerFlagF8New;
            gameControllerFlagF9Old = gameControllerFlagF9New;
            startGameButtonDownNew = false;
            leaveLobbyButtonDownNew = false;
            startGameButtonEnabledNew = false;
            leaveLobbyButtonEnabledNew = false;
            startGameButtonInteractableNew = false;
            leaveLobbyButtonInteractableNew = false;
            contractBoardAvailableNew = false;
            debriefingViewVisibilityNew = -1;
            debriefingViewRootActiveNew = false;
            debriefingViewRootActiveAvailable = false;
            debriefingButtonReadyNew = false;
            mainMenuBoardActiveNew = false;
            gameControllerFlagF8New = false;
            gameControllerFlagF9New = false;
            IntPtr mainManager = ReadSingletonInstance(mainManagerStaticAddress);
            if (mainManager != IntPtr.Zero)
            {
                IntPtr serverManager = game.Read<IntPtr>(mainManager + MainManagerServerManagerOffset);
                if (serverManager != IntPtr.Zero)
                {
                    IntPtr debriefingView = game.Read<IntPtr>(serverManager + ServerManagerDebriefingViewOffset);
                    IntPtr debriefingButton = game.Read<IntPtr>(serverManager + ServerManagerDebriefingButtonOffset);
                    IntPtr leaveButton = game.Read<IntPtr>(serverManager + ActiveMemoryLayout.ServerManagerLeaveButtonOffset);
                    IntPtr startButton = game.Read<IntPtr>(serverManager + ActiveMemoryLayout.ServerManagerStartGameButtonOffset);
                    debriefingViewVisibilityNew = ReadUiContainerVisibility(debriefingView);
                    if (debriefingView != IntPtr.Zero)
                    {
                        IntPtr debriefRoot = game.Read<IntPtr>(debriefingView + UiContainerRootGameObjectOffset);
                        debriefingViewRootActiveNew = ReadGameObjectActiveSelf(debriefRoot, out debriefingViewRootActiveAvailable);
                    }
                    debriefingButtonReadyNew =
                        ReadSelectableEnableCalled(debriefingButton)
                        && ReadSelectableInteractable(debriefingButton);
                    leaveLobbyButtonDownNew = ReadSelectablePointerDown(leaveButton);
                    startGameButtonDownNew = ReadSelectablePointerDown(startButton);
                    leaveLobbyButtonEnabledNew = ReadSelectableEnableCalled(leaveButton);
                    startGameButtonEnabledNew = ReadSelectableEnableCalled(startButton);
                    leaveLobbyButtonInteractableNew = ReadSelectableInteractable(leaveButton);
                    startGameButtonInteractableNew = ReadSelectableInteractable(startButton);
                }
                IntPtr levelSelectionManager = game.Read<IntPtr>(mainManager + MainManagerLevelSelectionManagerOffset);
                contractBoardAvailableNew = levelSelectionManager != IntPtr.Zero;
            }
            IntPtr connectToServer = ReadSingletonInstance(connectToServerStaticAddress);
            if (connectToServer != IntPtr.Zero)
            {
                mainMenuBoardActiveNew =
                    ReadGameObjectActiveSelf(game.Read<IntPtr>(connectToServer + ConnectToServerPrimaryMenuOffset), out _)
                    || ReadGameObjectActiveSelf(game.Read<IntPtr>(connectToServer + ConnectToServerSecondaryMenuOffset), out _)
                    || ReadGameObjectActiveSelf(game.Read<IntPtr>(connectToServer + ConnectToServerTertiaryMenuOffset), out _)
                    || IsAnyGameObjectActiveInArray(game.Read<IntPtr>(connectToServer + ConnectToServerMenuObjectsOffset), MaxMainMenuObjects);
            }
            IntPtr gameController = ReadSingletonInstance(gameControllerStaticAddress);
            if (gameController != IntPtr.Zero)
            {
                gameControllerFlagF8New = game.Read<bool>(gameController + ActiveMemoryLayout.GameControllerPrimaryFlagOffset);
                gameControllerFlagF9New = game.Read<bool>(gameController + ActiveMemoryLayout.GameControllerSecondaryFlagOffset);
            }
            if (startGameButtonDownOld != startGameButtonDownNew)
            {
                LogDiagnostic("Lobby Start button edge ("
                    + startGameButtonDownOld + " -> " + startGameButtonDownNew + ")");
            }
            if (leaveLobbyButtonDownOld != leaveLobbyButtonDownNew)
            {
                LogDiagnostic("Lobby Leave button edge ("
                    + leaveLobbyButtonDownOld + " -> " + leaveLobbyButtonDownNew + ")");
            }
            if (startGameButtonInteractableOld != startGameButtonInteractableNew)
            {
                LogDiagnostic("Lobby Start interactable edge ("
                    + startGameButtonInteractableOld + " -> " + startGameButtonInteractableNew + ")");
            }
            if (startGameButtonEnabledOld != startGameButtonEnabledNew)
            {
                LogDiagnostic("Lobby Start enabled edge ("
                    + startGameButtonEnabledOld + " -> " + startGameButtonEnabledNew + ")");
            }
            if (leaveLobbyButtonInteractableOld != leaveLobbyButtonInteractableNew)
            {
                LogDiagnostic("Lobby Leave interactable edge ("
                    + leaveLobbyButtonInteractableOld + " -> " + leaveLobbyButtonInteractableNew + ")");
            }
            if (leaveLobbyButtonEnabledOld != leaveLobbyButtonEnabledNew)
            {
                LogDiagnostic("Lobby Leave enabled edge ("
                    + leaveLobbyButtonEnabledOld + " -> " + leaveLobbyButtonEnabledNew + ")");
            }
            if (contractBoardAvailableOld != contractBoardAvailableNew)
            {
                LogDiagnostic("ContractBoard availability edge ("
                    + contractBoardAvailableOld + " -> " + contractBoardAvailableNew + ")");
            }
            if (debriefingViewVisibilityOld != debriefingViewVisibilityNew)
            {
                LogDiagnostic("Debriefing view state edge ("
                    + debriefingViewVisibilityOld + " -> " + debriefingViewVisibilityNew + ")");
            }
            if (gameControllerFlagF8Old != gameControllerFlagF8New)
            {
                LogDiagnostic("GameController primary flag edge ("
                    + gameControllerFlagF8Old + " -> " + gameControllerFlagF8New + ")");
            }
            if (gameControllerFlagF9Old != gameControllerFlagF9New)
            {
                LogDiagnostic("GameController secondary flag edge ("
                    + gameControllerFlagF9Old + " -> " + gameControllerFlagF9New + ")");
            }

            exitLevelFlagOld = exitLevelFlagNew;
            exitLevelFlagNew = ReadAnyExitLevelTruckUnloadFlag(levelController, out bool hasExitLevel);
            exitSignalAvailable = hasExitLevel;

            exitTriggerHasPlayersOld = exitTriggerHasPlayersNew;
            exitTriggerHasPlayersNew = ReadAnyExitTriggerHasPlayers(levelController, out bool hasExitTrigger);
            exitTriggerSignalAvailable = hasExitTrigger;
            exitTriggerContainsLocalPlayerOld = exitTriggerContainsLocalPlayerNew;
            exitTriggerContainsLocalPlayerNew = ReadAnyExitTriggerContainsLocalPlayer(levelController, localPlayer, out bool hasExitTriggerLocalPlayer);
            if (!exitTriggerSignalAvailable)
                exitTriggerSignalAvailable = hasExitTriggerLocalPlayer;

            localPlayerInTruckListOld = localPlayerInTruckListNew;
            localPlayerInTruckListNew = ReadListContainsLocalPlayer(cctvPlayersList, localPlayer, out bool _);
            for (int i = 0; i < CctvTruckBoolOffsets.Length; i++)
            {
                cctvTruckBoolOld[i] = cctvTruckBoolNew[i];
                cctvTruckBoolNew[i] = cctvController != IntPtr.Zero && game.Read<bool>(cctvController + CctvTruckBoolOffsets[i]);
                if (cctvTruckBoolOld[i] != cctvTruckBoolNew[i])
                {
                    LogDiagnostic("CCTV truck bool edge 0x" + CctvTruckBoolOffsets[i].ToString("X")
                        + " (" + cctvTruckBoolOld[i] + " -> " + cctvTruckBoolNew[i] + ")");
                }
            }
            bool cctvTruckPresenceOld = cctvTruckBoolOld.Length > CctvTruckPresenceOffsetIndex && cctvTruckBoolOld[CctvTruckPresenceOffsetIndex];
            bool cctvTruckPresenceNew = cctvTruckBoolNew.Length > CctvTruckPresenceOffsetIndex && cctvTruckBoolNew[CctvTruckPresenceOffsetIndex];

            if (exitSignalAvailable && exitLevelFlagOld != exitLevelFlagNew)
            {
                LogDiagnostic("Truck unload signal edge (" + exitLevelFlagOld + " -> " + exitLevelFlagNew + ")");
            }

            if (exitTriggerSignalAvailable && exitTriggerHasPlayersOld != exitTriggerHasPlayersNew)
            {
                LogDiagnostic("Truck exit trigger players edge (" + exitTriggerHasPlayersOld + " -> " + exitTriggerHasPlayersNew + ")");
            }
            if (exitTriggerSignalAvailable && exitTriggerContainsLocalPlayerOld != exitTriggerContainsLocalPlayerNew)
            {
                LogDiagnostic("Truck exit trigger local-player edge (" + exitTriggerContainsLocalPlayerOld + " -> " + exitTriggerContainsLocalPlayerNew + ")");
            }

            if (startArmedForMapLoad
                && !truckLoadedStartEdge
                && localPlayer != IntPtr.Zero
                && (!loadingSignalAvailable || !loadingFlagNew))
            {
                truckLoadedStartEdge = true;
            }

            if (startedTimerBefore && keySpawnedNew)
            {
                sawTruckKeySinceStart = true;
            }

            if (startedTimerBefore && levelController != IntPtr.Zero && !loadingFlagNew)
            {
                bool localPlayerLikelyDeadOrDetached = localPlayer == IntPtr.Zero || localPlayerFirstPersonMissingNow;
                if (localPlayerDeadBodyPresentNow)
                {
                    localPlayerDeathEvidenceSeenSinceStart = true;
                }

                if (localPlayerLikelyDeadOrDetached)
                {
                    if (localPlayerMissingInContractFrames < int.MaxValue - 1)
                        localPlayerMissingInContractFrames++;
                }
                else
                {
                    localPlayerMissingInContractFrames = 0;
                }

                if (!deathLeaveLikelySinceStart
                    && localPlayerDeathEvidenceSeenSinceStart
                    && (localPlayerDeadBodyPresentNow
                        || localPlayerFirstPersonMissingNow
                        || localPlayerMissingInContractFrames >= 10))
                {
                    deathLeaveLikelySinceStart = true;
                    logger?.Log("Death-leave signal armed: confirmed death evidence in-contract"
                        + " deadBody=" + localPlayerDeadBodyPresentNow
                        + " firstPersonMissing=" + localPlayerFirstPersonMissingNow
                        + " missingFrames=" + localPlayerMissingInContractFrames);
                }
            }
            else
            {
                localPlayerMissingInContractFrames = 0;
            }

            if (startedTimerBefore && exitTriggerSignalAvailable && exitTriggerHasPlayersNew)
            {
                sawTruckExitTriggerSignalSinceStart = true;
            }

            if (startedTimerBefore && exitSignalAvailable && (exitLevelFlagNew || exitLevelFlagOld))
            {
                sawTruckUnloadSignalSinceStart = true;
            }

            if (startedTimerBefore && exitTriggerSignalAvailable && (exitTriggerContainsLocalPlayerNew || exitTriggerContainsLocalPlayerOld))
            {
                sawTruckExitTriggerSignalSinceStart = true;
            }
            if (startedTimerBefore && cctvTruckPresenceOld && !cctvTruckPresenceNew)
            {
                sawTruckPresenceDropSinceStart = true;
            }
            if (startedTimerBefore && sawTruckPresenceDropSinceStart && !cctvTruckPresenceOld && cctvTruckPresenceNew)
            {
                sawTruckPresenceReturnSinceStart = true;
            }
            bool pauseMenuLikelyOld = pcMenuBoolOld.Length >= 2 && pcMenuBoolOld[0] && pcMenuBoolOld[1];
            bool pauseMenuLikelyNew = pcMenuBoolNew.Length >= 2 && pcMenuBoolNew[0] && pcMenuBoolNew[1];
            if (pauseMenuLikelyNew)
                pauseMenuLikelyFramesAgo = 0;
            else if (pauseMenuLikelyFramesAgo < int.MaxValue - 1)
                pauseMenuLikelyFramesAgo++;

            bool loadingEdgeStarted = loadingFlagNew && !loadingFlagOld;
            bool loadingEdgeFinished = !loadingFlagNew && loadingFlagOld;
            bool resetWhenAtLobby = settings != null && settings.ResetWhenAtLobby;
            bool useMultiContract = settings != null && settings.EnableMultiContract;
            bool localPlayerLikelyPresent = localPlayer != IntPtr.Zero || lastKnownLocalPlayer != IntPtr.Zero;
            bool inLobbyNow = levelController == IntPtr.Zero;
            bool cctvTruckFlagOld = cctvTruckBoolOld.Length > 0 && cctvTruckBoolOld[0];
            bool cctvTruckFlagNew = cctvTruckBoolNew.Length > 0 && cctvTruckBoolNew[0];
            bool cctvTruckFadeOld = cctvTruckBoolOld.Length > 2 && cctvTruckBoolOld[2];
            bool cctvTruckFadeNew = cctvTruckBoolNew.Length > 2 && cctvTruckBoolNew[2];

            UpdateLoadRemovalState(levelController, truckLoadedStartEdge, loadingFlagNew);

            if (startedTimerBefore
                && !shouldSplit
                && sawTruckKeySinceStart
                && wasInContract
                && levelController != IntPtr.Zero
                && loadingEdgeStarted)
            {
                bool hasTruckTriggerSignal =
                    exitTriggerSignalAvailable
                    && (exitTriggerHasPlayersNew
                        || exitTriggerHasPlayersOld
                        || exitTriggerContainsLocalPlayerNew
                        || exitTriggerContainsLocalPlayerOld
                        || sawTruckExitTriggerSignalSinceStart);

                bool hasTruckUnloadStateSignal =
                    exitSignalAvailable
                    && (exitLevelFlagNew || exitLevelFlagOld || sawTruckUnloadSignalSinceStart);

                // Use the truck exit trigger containing the local player as the authoritative
                // end signal. The unload bool can be missing/late on some runs.
                bool hasStrictTruckUnloadSignal = hasTruckTriggerSignal || hasTruckUnloadStateSignal;
                bool relaxedSplitAllowed = useMultiContract && hasSplitThisRun;
                bool shouldEndForTruckLeave =
                    (settings == null || settings.EndOnTruckUnload)
                    && hasStrictTruckUnloadSignal
                    && (relaxedSplitAllowed || sawTruckPresenceDropSinceStart);
                bool cctvTruckPresenceNow =
                    CctvTruckBoolOffsets.Length > CctvTruckPresenceOffsetIndex
                    && cctvTruckBoolNew[CctvTruckPresenceOffsetIndex];
                bool menuDrivenTransition =
                    pauseMenuLikelyOld
                    || pauseMenuLikelyNew
                    || pauseMenuLikelyFramesAgo <= PauseMenuRecentFrames;
                bool fallbackTruckLeaveSignal =
                    (settings == null || settings.EndOnTruckUnload)
                    && cctvTruckPresenceNow
                    && (relaxedSplitAllowed || sawTruckPresenceReturnSinceStart)
                    && !menuDrivenTransition;
                bool deathLeaveSignal =
                    settings != null
                    && settings.SplitOnDeathLeave
                    && deathLeaveLikelySinceStart;

                if (shouldEndForTruckLeave || fallbackTruckLeaveSignal || deathLeaveSignal)
                {
                    shouldSplit = true;
                    pendingResetAfterNonEndLeave = false;
                    if (shouldEndForTruckLeave)
                    {
                        logger?.Log("Split candidate: truck unload signal confirmed");
                    }
                    else if (fallbackTruckLeaveSignal)
                    {
                        logger?.Log("Split candidate fallback: CCTV truck presence");
                    }
                    else if (deathLeaveSignal)
                    {
                        logger?.Log("Split candidate: death leave enabled");
                    }
                }
                else
                {
                    LogDiagnostic("Loading edge strict check failed"
                        + " strict=" + hasStrictTruckUnloadSignal
                        + " unloadSignal=" + hasTruckUnloadStateSignal
                        + " triggerSignal=" + hasTruckTriggerSignal
                        + " triggerHasPlayers=" + (exitTriggerHasPlayersNew || exitTriggerHasPlayersOld)
                        + " triggerLocalPlayer=" + (exitTriggerContainsLocalPlayerNew || exitTriggerContainsLocalPlayerOld)
                        + " localPlayerNull=" + (localPlayer == IntPtr.Zero)
                        + " firstPersonMissing=" + localPlayerFirstPersonMissingNow
                        + " truckPresenceNow=" + cctvTruckPresenceNow
                        + " truckListPresence=" + (localPlayerInTruckListOld || localPlayerInTruckListNew)
                        + " cctv90=" + cctvTruckBoolNew[0]
                        + " cctvA0=" + cctvTruckBoolNew[1]
                        + " cctvA1=" + cctvTruckBoolNew[2]
                        + " deadBody=" + localPlayerDeadBodyPresentNow
                        + " deathEvidenceSeen=" + localPlayerDeathEvidenceSeenSinceStart
                        + " deathLeaveLikely=" + deathLeaveLikelySinceStart
                        + " truckDropSeen=" + sawTruckPresenceDropSinceStart
                        + " truckReturnSeen=" + sawTruckPresenceReturnSinceStart
                        + " pcMenu20=" + pcMenuBoolNew[0]
                        + " pcMenu21=" + pcMenuBoolNew[1]
                        + " pauseMenuRecentFrames=" + pauseMenuLikelyFramesAgo
                        + " menuDriven=" + menuDrivenTransition);

                    // Only arm a non-end-leave reset when not in multi-contract mode
                    // after a split. In multi-contract runs, we never want a lobby
                    // reset just because the leave wasn't classified as an "end".
                    if (resetWhenAtLobby && !(useMultiContract && hasSplitThisRun))
                    {
                        pendingResetAfterNonEndLeave = true;
                        logger?.Log("Reset armed: non-end leave transition");
                    }

                    // When Multi-Contract + Load Removal are on, still run load removal
                    // on normal leaves (no split): pause during loading, unpause in lobby/next contract.
                    if (useMultiContract && hasSplitThisRun && settings != null && settings.EnableLoadTimeRemoval)
                    {
                        loadRemovalState = LoadRemovalState.FirstLoading;
                        loadRemovalFirstPauseStartUtc = DateTime.UtcNow;
                        loadRemovalLobbyReadyConsecutiveFrames = 0;
                        loadRemovalFirstLoadingSawDebriefHidden = false;
                        loadRemovalFirstLoadingRenderReleaseArmed = false;
                        loadRemovalFirstLoadingRenderBaseline = 0;
                        loadRemovalSecondPauseStartUtc = DateTime.MinValue;
                        loadRemovalInLobbySinceUtc = DateTime.MinValue;
                        loadRemovalExpectDebrief = false;
                        logger?.Log("Load removal: normal leave -> pausing for load");
                    }
                }
            }

            if (startedTimerBefore
             && !shouldSplit
             && resetWhenAtLobby
             && pendingResetAfterNonEndLeave
             && loadingEdgeFinished)
            {
                // In multi-contract runs after a split, do not turn a non-end
                // leave into a reset; the run should continue to the next contract.
                if (!suppressResetUntilNextStart && !(useMultiContract && hasSplitThisRun))
                {
                    shouldReset = true;
                    logger?.Log("Reset candidate: non-end leave settled");
                }

                pendingResetAfterNonEndLeave = false;
            }

            bool atLobbyNow = !loadingFlagNew
                           && levelController == IntPtr.Zero;

            if (startedTimerBefore && !shouldSplit && !suppressResetUntilNextStart && atLobbyNow && resetWhenAtLobby)
                lobbyStableFrameCount++;
            else
                lobbyStableFrameCount = 0;

            if (startedTimerBefore
             && !shouldSplit
             && !suppressResetUntilNextStart
             && resetWhenAtLobby
             && !(useMultiContract && hasSplitThisRun)
             && lobbyStableFrameCount >= LobbyStableFramesRequired)
            {
                shouldReset = true;
                pendingResetAfterNonEndLeave = false;
            }

            hadLocalPlayerLastFrame = localPlayerLikelyPresent;
            lastLevelController = levelController;
        }

        private void PrimePlayerSignals(IntPtr player)
        {
            moveInputNew = default(Vector2f);
            menuOpenNew = false;
            interactInputNew = IsGameForeground() && IsVirtualKeyDown(VirtualKeyLeftMouse);
            journalKeyNew = IsGameForeground() && IsVirtualKeyDown(VirtualKeyJournal);
            Array.Clear(journalControllerStateNew, 0, journalControllerStateNew.Length);
            journalOpenNew = ReadJournalOpen(player);
            Array.Clear(pcMenuBoolNew, 0, pcMenuBoolNew.Length);

            IntPtr firstPersonController = ReadFirstPersonController(player);
            if (firstPersonController != IntPtr.Zero)
            {
                moveInputNew = game.Read<Vector2f>(firstPersonController + 0x70); // FirstPersonController movement input
                for (int i = 0; i < FirstPersonBoolOffsets.Length; i++)
                    firstPersonBoolNew[i] = game.Read<bool>(firstPersonController + FirstPersonBoolOffsets[i]);
            }

            IntPtr pcMenu = ReadPcMenu(player);
            if (pcMenu != IntPtr.Zero)
            {
                for (int i = 0; i < PcMenuBoolOffsets.Length; i++)
                {
                    bool value = game.Read<bool>(pcMenu + PcMenuBoolOffsets[i]);
                    pcMenuBoolNew[i] = value;
                    menuOpenNew |= value;
                }
            }

            for (int i = 0; i < PlayerBoolOffsets.Length; i++)
                playerBoolNew[i] = game.Read<bool>(player + PlayerBoolOffsets[i]);

            moveInputOld = moveInputNew;
            menuOpenOld = menuOpenNew;
            interactInputOld = interactInputNew;
            journalOpenOld = journalOpenNew;
            journalKeyOld = journalKeyNew;
            Array.Copy(journalControllerStateNew, journalControllerStateOld, journalControllerStateNew.Length);
            Array.Copy(pcMenuBoolNew, pcMenuBoolOld, pcMenuBoolNew.Length);
            for (int i = 0; i < PlayerBoolOffsets.Length; i++)
                playerBoolOld[i] = playerBoolNew[i];
            for (int i = 0; i < FirstPersonBoolOffsets.Length; i++)
                firstPersonBoolOld[i] = firstPersonBoolNew[i];
        }

        private void UpdatePlayerSignals(IntPtr player)
        {
            moveInputOld = moveInputNew;
            menuOpenOld = menuOpenNew;
            interactInputOld = interactInputNew;
            journalOpenOld = journalOpenNew;
            journalKeyOld = journalKeyNew;
            Array.Copy(journalControllerStateNew, journalControllerStateOld, journalControllerStateNew.Length);
            Array.Copy(pcMenuBoolNew, pcMenuBoolOld, pcMenuBoolNew.Length);
            for (int i = 0; i < PlayerBoolOffsets.Length; i++)
                playerBoolOld[i] = playerBoolNew[i];
            for (int i = 0; i < FirstPersonBoolOffsets.Length; i++)
                firstPersonBoolOld[i] = firstPersonBoolNew[i];

            IntPtr firstPersonController = ReadFirstPersonController(player);
            for (int i = 0; i < FirstPersonBoolOffsets.Length; i++)
                firstPersonBoolNew[i] = false;
            if (firstPersonController != IntPtr.Zero)
            {
                moveInputNew = game.Read<Vector2f>(firstPersonController + 0x70); // FirstPersonController movement input
                for (int i = 0; i < FirstPersonBoolOffsets.Length; i++)
                    firstPersonBoolNew[i] = game.Read<bool>(firstPersonController + FirstPersonBoolOffsets[i]);
            }
            else
            {
                moveInputNew = default(Vector2f);
            }

            IntPtr pcMenu = ReadPcMenu(player);
            interactInputNew = IsGameForeground() && IsVirtualKeyDown(VirtualKeyLeftMouse);
            journalKeyNew = IsGameForeground() && IsVirtualKeyDown(VirtualKeyJournal);
            Array.Clear(journalControllerStateNew, 0, journalControllerStateNew.Length);
            journalOpenNew = ReadJournalOpen(player);
            menuOpenNew = false;
            Array.Clear(pcMenuBoolNew, 0, pcMenuBoolNew.Length);
            if (pcMenu != IntPtr.Zero)
            {
                for (int i = 0; i < PcMenuBoolOffsets.Length; i++)
                {
                    bool value = game.Read<bool>(pcMenu + PcMenuBoolOffsets[i]);
                    pcMenuBoolNew[i] = value;
                    menuOpenNew |= value;
                }
            }

            for (int i = 0; i < PlayerBoolOffsets.Length; i++)
                playerBoolNew[i] = game.Read<bool>(player + PlayerBoolOffsets[i]);

            if (menuOpenOld != menuOpenNew)
                LogDiagnostic("Menu open edge (" + menuOpenOld + " -> " + menuOpenNew + ")");
        }

        private void AdvancePlayerSignalsWithoutChanges()
        {
            moveInputOld = moveInputNew;
            menuOpenOld = menuOpenNew;
            interactInputOld = interactInputNew;
            journalOpenOld = journalOpenNew;
            journalKeyOld = journalKeyNew;
            Array.Copy(journalControllerStateNew, journalControllerStateOld, journalControllerStateNew.Length);
            Array.Copy(pcMenuBoolNew, pcMenuBoolOld, pcMenuBoolNew.Length);
            for (int i = 0; i < PlayerBoolOffsets.Length; i++)
                playerBoolOld[i] = playerBoolNew[i];
            for (int i = 0; i < FirstPersonBoolOffsets.Length; i++)
                firstPersonBoolOld[i] = firstPersonBoolNew[i];
        }

        private IntPtr ReadFirstPersonController(IntPtr networkPlayer)
        {
            IntPtr localPlayer = ReadLocalPlayerObject(networkPlayer);
            return localPlayer == IntPtr.Zero
                ? IntPtr.Zero
                : game.Read<IntPtr>(localPlayer + ActiveMemoryLayout.FirstPersonControllerOffset);
        }

        private IntPtr ReadPcMenu(IntPtr networkPlayer)
        {
            IntPtr localPlayer = ReadLocalPlayerObject(networkPlayer);
            return localPlayer == IntPtr.Zero
                ? IntPtr.Zero
                : game.Read<IntPtr>(localPlayer + ActiveMemoryLayout.PcMenuOffset);
        }

        private bool ReadJournalOpen(IntPtr networkPlayer)
        {
            // The current build exposes LocalPCPlayer -> LocalJournalController ->
            // JournalController -> journalMenu. Older profiles still retain the
            // foreground interaction path when this chain is unavailable.
            if (ActiveMemoryLayout != PhasmophobiaBuildProfiles.V021Layout)
                return false;

            IntPtr localPlayer = ReadLocalPlayerObject(networkPlayer);
            if (localPlayer == IntPtr.Zero)
                return false;

            IntPtr localJournal = game.Read<IntPtr>(localPlayer + LocalPcPlayerJournalControllerOffset);
            if (localJournal == IntPtr.Zero)
                return false;
            journalControllerStateNew[0] = game.Read<bool>(localJournal + LocalJournalControllerStateOneOffset);
            journalControllerStateNew[1] = game.Read<bool>(localJournal + LocalJournalControllerStateTwoOffset);
            IntPtr journal = game.Read<IntPtr>(localJournal + LocalJournalControllerJournalOffset);
            if (journal == IntPtr.Zero)
                return false;
            journalControllerStateNew[2] = game.Read<bool>(journal + JournalControllerOpenStateOffset);
            IntPtr journalMenu = game.Read<IntPtr>(journal + JournalControllerJournalMenuOffset);
            return ReadGameObjectActiveSelf(journalMenu, out bool available) && available;
        }

        private bool IsGameForeground()
        {
            try
            {
                IntPtr foregroundWindow = GetForegroundWindow();
                if (foregroundWindow == IntPtr.Zero || game?.Process == null)
                    return false;

                GetWindowThreadProcessId(foregroundWindow, out uint foregroundProcessId);
                return foregroundProcessId == (uint)game.Process.Id;
            }
            catch
            {
                return false;
            }
        }

        private static bool IsVirtualKeyDown(int virtualKey) =>
            (GetAsyncKeyState(virtualKey) & 0x8000) != 0;

        [DllImport("user32.dll")]
        private static extern short GetAsyncKeyState(int virtualKey);

        [DllImport("user32.dll")]
        private static extern IntPtr GetForegroundWindow();

        [DllImport("user32.dll")]
        private static extern uint GetWindowThreadProcessId(IntPtr window, out uint processId);

        private IntPtr ReadLocalPlayerObject(IntPtr networkPlayer)
        {
            if (networkPlayer == IntPtr.Zero)
                return IntPtr.Zero;

            return ActiveMemoryLayout.UsesNestedLocalPlayer
                ? game.Read<IntPtr>(networkPlayer + ActiveMemoryLayout.NetworkPlayerLocalPlayerOffset)
                : networkPlayer;
        }

        private struct Vector2f
        {
#pragma warning disable CS0649
            public float X;
            public float Y;
#pragma warning restore CS0649

            public bool HasMagnitude(float threshold)
            {
                float sqr = (X * X) + (Y * Y);
                return sqr >= (threshold * threshold);
            }
        }
    }
}
