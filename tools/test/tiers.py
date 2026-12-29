"""The three test tiers as data (owner, 2026-12-28). check.py runs them; test_check.py keeps these tables true.

merge   at most 4 minutes, build included: the MAIN checks of the areas the change touches (the tables below).
medium  at most 15 minutes: every suite and check but the mega ones; once every MEDIUM_EVERY merges into main.
mega    no limit, everything; at the end of a track, and before a push.

Every test is in medium and mega because those run the suites whole. Only merge picks. To MOVE A TEST UP (out of merge)
add "Class.Method" or "Class" to UP; to take one into merge name it in an area. An area's classes should check the
main behaviour, not edge cases, and be quick.
"""

BUDGET = {"merge": 240, "medium": 900}  # seconds of wall time; over it check.py says so and lists the slowest tests
MEDIUM_EVERY = 6  # merges into main since the last green medium (or mega) run; the next merge is refused

# Never in merge, even when their class is picked: slow, and the main behaviour has a quick test beside them.
UP = (
    "ReplayTests.BackwardSeeksOnAFortyMinuteReplayAreInstant",  # ~170 s; quick: RecordedReplayResimulatesToIdenticalHashes
    "ReplayTests.CheckpointRingSeeksBackOnARichWorld",  # ~20 s; the same quick one
    "ReplayTests.DamagedAndIncompatibleFilesFailCleanly",  # ~15 s, edge cases
    "UpgradeTests.EveryTechBlueprintSpawnsCompleteThroughDebugSpawn",  # ~50 s; quick: LeanBlueprintSpawnTests
    "AiTechTests.AiTechGameContinuesIdenticallyAfterSaveLoad",  # ~18 s
    "AiTechTests.AiReachesTech2OnFixedSeed",  # ~13 s; the AI is not developed further
    "MapGeneratorTests.LargeMapGeneratesQuickly",  # a timing check
    "GamesInARowTests",  # ~30 s
    "CadAimTests.EveryShotLeavesABarrelThatPointsAtTheEnemy",  # ~60 s loaded; quick: EveryArmedModelShootsAlongItsBarrels
    "CadAimTests.MeasureTheRemoteGuns",  # ~15 s, a measurement
    # 15-65 s each on a loaded machine; the quick test or line beside each one:
    "ReplayTests.SaveGameKeepsTheFullReplayAndContinuesIt",  # RecordedReplayResimulates..., "mp save"
    "ReplayTests.CheckpointRingSeeksBackToTheSameStateAsAStraightRun",  # the same
    "ReplayTests.TamperedCommandIsReportedAsDesync",  # an edge case
    "AiTests.AiVersusAiReachesCombat",  # "soak lean" plays AI games
    "AiTests.AiGameIsDeterministicAcrossThreadCounts",  # "soak lean" at 1 and 4 threads
    "AiSaveLoadTests.AiBattleContinuesIdenticallyAfterSaveLoad",  # PersistenceTests; the AI is not developed further
    "FuzzTests.ShortInvalidFuzzRunIsCleanAndDeterministic",  # ShortMixedFuzzRunIsClean
    "EndingTests.ALostWindowSavesTheGameToo",  # AutosaveTests
    "MusicTests",  # ~60 s; MixerTests, SynthTests
    "SettingsOnVulkanTests.EveryOptionChangesThePictureAndBack",  # ~20 s
)

# Always, when the suite runs.
SIM_CORE = ("CoreTests", "SaveCoverageTests", "PersistenceTests", "BlueprintFieldUseTests", "CheckPyTests")
# The program draws: the menus and a game, on the processor-only driver (~10 s): the quick stand-in for the picture tests.
CLIENT_CORE = ("RaylibFilesTests", "ArchitectureDocsTests", "FirstSnapshotTests", "VulkanFrameTests.ThePictureComesWithoutAWindow")

# (path patterns, test classes): fnmatch, "*" also matches "/". A changed path takes every area that matches it.
SIM_AREAS = {
    "movement": (("src/Rts.Sim/Pathfinding/*", "src/Rts.Sim/Systems/Movement*", "src/Rts.Sim/Orders/Formations*"),
                 ("MovementTests", "PathfindingTests", "FormationTests", "AirFlightTests")),
    "naval": (("src/Rts.Sim/Naval/*",), ("NavalTests", "SubmarineTests")),
    "combat": (("src/Rts.Sim/Combat/*", "src/Rts.Sim/Strategic/*", "src/Rts.Sim/Commander/*", "src/Rts.Sim/Experimental/*",
                "src/Rts.Sim/Systems/Damage*"),
               ("CombatTests", "WeaponRulesTests", "LineOfFireTests", "AimDelayTests", "StrategicTests", "ExperimentalTests")),
    "economy": (("src/Rts.Sim/Economy/*",), ("EconomyTests", "ConstructionTests", "AdjacencyTests", "FactoryExitTests", "UpgradeTests")),
    "orders": (("src/Rts.Sim/Orders/*", "src/Rts.Sim/Systems/Command*", "src/Rts.Sim/Systems/Order*"),
               ("QueueEditTests", "AreaOrderTests", "PauseTests")),
    "intel": (("src/Rts.Sim/Intel/*",), ("IntelTests", "StealthTests")),
    "transport": (("src/Rts.Sim/Transport/*",), ("TransportTests",)),
    "ai": (("src/Rts.Sim/AI/*",), ("AiTests", "AiSaveLoadTests")),
    "map": (("src/Rts.Sim/Map/*", "data/maps/*", "tools/maps/*"), ("MapFileTests", "MapPropsTests", "BiomeMapTests")),
    "blueprints": (("src/Rts.Sim/Data/*", "data/blueprints/*", "data/factions*"),
                   ("FactionTests", "ExtraBlueprintTests", "BlueprintSchemaV2Tests", "BlueprintLinkTests", "LeanBlueprintSpawnTests", "BalanceSheetTests")),
    "persistence": (("src/Rts.Sim/Persistence/*",), ("ReplayTests", "SaveMigrationTests", "SaveFixtureTests", "ReplayCorpusTests")),
    "snapshot": (("src/Rts.Sim/Snapshot/*",), ("SnapshotStreamTests",)),
    "world": (("src/Rts.Sim/World/*", "src/Rts.Sim/Core/*", "src/Rts.Sim/Systems/*", "src/Rts.Sim/Sim*.cs"),
              ("MovementTests", "CombatTests", "EconomyTests", "DeterministicMathTests")),
    "rules": (("src/Rts.Sim/Rules/*", "src/Rts.Sim/Game*.cs", "src/Rts.Sim/PrebuiltBase.cs"),
              ("LobbyRulesTests", "GameOptionsTests")),
    # the scenario files themselves are run by the "scenario all" line (ScenarioTests takes ~100 s)
    "scenario": (("src/Rts.Sim/Scenario/*", "data/scenarios/*", "data/sandbox/*"), ("SandboxTests",)),
    "harness": (("src/Rts.Sim/Testing/*",), ("SimCoverageTests", "CoverageListsTests", "FuzzTests", "CrossOsCheckTests")),
    "hitboxes": (("data/hitboxes.json",), ("HitboxTests",)),
    "armor": (("data/armor.json",), ("BlueprintSchemaV2Tests", "WeaponRulesTests")),
}
CLIENT_AREAS = {
    "drawing": (("src/Rts.Client/Rendering/*", "src/Rts.Client/Shaders/*", "src/Rts.Client/Backend/*", "src/Rts.Platform/*",
                 "src/Rts.Gpu/*"),
                ("UnitPassTests", "UnitBonesTests", "SceneWrecksTests", "ShieldsDrawTests", "EffectsDrawTests",
                 "ShapesDrawTests", "InterfaceSheetTests", "VulkanFrameTests.TheEmptyMapIsDrawnAndIsTheSameTwice")),
    "water": (("src/Rts.Client/*Water*", "src/Rts.Client/Shaders/water*"),
              ("WaterMapTests", "WaterSkyTests", "VulkanWaterFrameTests.WavesBendWhatLiesUnderWater")),
    # loading, walking, aiming; WeaponSystem: the weapon waits for the CAD model's aim
    "cad": (("src/Rts.Client/*Cad*", "src/Rts.Client/Rendering/Cad/*", "data/models/cad/*", "src/Rts.Sim/Combat/WeaponSystem*"),
            ("CadLibraryTests", "CadManifestTests", "CadLightModelTests", "CadWalkTests", "CadStageWalkTests",
             "CadLocomotionRigTests", "CadDriverTests", "CadAimTests", "CadModelTests", "CadPoseTests", "CadSpineTests", "CadFightTests", "CadSkeletonTests", "CadStageTests",
             "CadTestUnitTests", "CadReaderTests", "StageOnVulkanTests")),
    "net": (("src/Rts.Net/*", "src/Rts.Client/*Net*"), ("NetGameConfigTests", "GameOptionsClientTests")),
    "ui": (("src/Rts.Client/UI/*", "src/Rts.Client/Menus/*", "src/Rts.Client/Sandbox/*"),
           ("UiLayoutTests", "UiSkinTests", "AppSettingsTests", "SaveLoadUiTests", "SandboxConsoleTests")),
    "input": (("src/Rts.Client/Input/*", "src/Rts.Client/*Camera*"),
              ("InputHabitsTests", "KeyBindingTests", "UnitPickerTests", "SelectionMathTests", "ArmyCommandsTests")),
    "audio": (("src/Rts.Client/Audio/*", "data/audio/*"),
              ("MixerTests", "SynthTests", "SoundRecipeTests", "VoiceTests")),
    "game": (("src/Rts.Client/Persistence/*", "src/Rts.Client/Game*", "src/Rts.Client/Program.cs", "src/Rts.Client/ClientOptions*",
              "src/Rts.Client/Ending.cs"),
             ("AutosaveTests", "GameConfigTests")),
    "frame": (("src/Rts.Client/SnapshotInterpolator.cs", "src/Rts.Client/FrameClock.cs", "src/Rts.Client/GroundPick.cs"),
              ("PoseTableTests", "FixedPumpTests", "UnitPickerTests")),
    "fx": (("data/effects/*", "src/Rts.Client/Rendering/Fx/*"), ("FxLibraryTests", "EffectRowsTests", "FxGoldenTests")),
    "fonts": (("data/fonts/*",), ("UiFontTests",)),
    "textures": (("data/textures/*",), ("UnitMaterialsTests",)),
    "models": (("data/models/*", "data/hitboxes.json", "data/blueprints/*"), ("HitboxFitTests",)),
    "shots": (("data/visual/*", "src/Rts.Client/Shot*"), ("ShotListTests", "ShotListCompareTests")),
    "sandbox data": (("data/sandbox/*",), ("SandboxGroupConsoleTests",)),
}

# The files of src/ and data/ that no area names: merge checks them with the core tests only (test_check.py keeps every
# other file in an area). A file Foo.cs with a FooTests class still runs it.
CORE_ONLY = (
    "*.csproj", "*.md", "*.props", "*.targets",
    "src/Rts.Client/AppIcon.cs", "src/Rts.Client/AppVersion.cs", "src/Rts.Client/ColorUtil.cs",
    "src/Rts.Client/CrashLog.cs", "src/Rts.Client/CrossOsVerify.cs", "src/Rts.Client/ModelStudio.cs",
    "src/Rts.Client/*Scene.cs",  # the --scene pictures
)
