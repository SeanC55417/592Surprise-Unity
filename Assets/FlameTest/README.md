# Flame test (lab 12)

Scene `Assets/Scenes/FlameTest.unity`, built by **Tools > Labs > Build Flame Test** (`Editor/FlameTestSceneBuilder.cs`, using
`Assets/Editor/LabBuild/LabSceneKit.cs`). Models: `Assets/Models/FlameTest/`; the notebook
is the shared model (Assets/Models/LabShared). Rebuilding replaces hand edits. Lighting is not baked.

No lab-specific runtime scripts. The loop, striker and goggles move with `PourAction` (poses only, no liquid); the gas tap lever and
notebook cover are `HingeController`; the three flames (blue, copper blue-green, lithium red) are swapped with `SetActive`.

| # | Step | Interaction |
|---|---|---|
| 1 | 01_WalkToBench | walk-in |
| 2 | 02_PutOnGoggles | click the goggles (they rise to eye level and vanish) |
| 3 | 03_PlaceBurner | grab and snap the burner onto the heat mat; the gas hose appears |
| 4 | 04_OpenGasTap | click the tap lever |
| 5 | 05_CleanLoopInHCl | click the HCl beaker; the loop dips (**pre**) |
| 6 | **06_IgniteBurner (trigger)** | click the striker; the blue flame lights; the 3 s surprise hold follows |
| 7 | 07_BurnLoopClean | click the burner; the loop is held in the flame (**post**) |
| 8 | 08_DipSampleA | click dish A (CuCl2) |
| 9 | 09_FlameSampleA | click the burner; the flame turns blue-green |
| 10 | 10_ViewSpectroscope | POI close-up: drag the spectroscope beside the flame, turn it level (Q/E) |
| 11 | 11_MatchLines | click the emission chart to return the spectroscope to the bench |
| 12 | 12_CleanLoopAgain | click the HCl beaker; the flame goes back to blue |
| 13 | 13_DipSampleB | click dish B (LiCl) |
| 14 | 14_FlameSampleB | click the burner; the flame turns red |
| 15 | 15_RecordColors | click the notebook |

Surprise: `BunsenBurner` (Blender clip via `SurpriseRig`): crouch, 8.5 cm hop with one twirl, squash on landing, settle, 2.0 s,
ends at rest. The flame rides along and stays its normal blue, so no salt colour is shown.

After a rebuild, check the loop and striker positions, the goggles animation and the close-up camera in step 10.
There is no spectroscope view overlay; step 11 is a click on the chart.
