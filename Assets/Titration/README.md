# Acid–base titration (lab 4)

Scene `Assets/Scenes/Titration.unity`, built by **Tools > Labs > Build Titration** (`Editor/TitrationSceneBuilder.cs`, using
`Assets/Editor/LabBuild/LabSceneKit.cs`). Models: `Assets/Models/Titration/`; the clamp
stand and notebook are the shared models (Assets/Models/LabShared). Rebuilding replaces hand edits. Lighting is not baked.

No lab-specific runtime scripts. Pours and the burette drain are `PourAction`; stopcock, stirrer switch and notebook cover are
`HingeController`; the stir bar spins with `SpinController`; the endpoint pink and the power light are `SetActive` swaps.

| # | Step | Interaction |
|---|---|---|
| 1 | 01_WalkToBench | walk-in |
| 2 | 02_ClampBurette | grab and snap the burette into the clamp |
| 3 | 03_InsertFunnel | snap the funnel into the burette top |
| 4 | 04_FillBurette | click the NaOH bottle; it pours, the burette fills to 0.50 mL; completes when the pour ends |
| 5 | 05_RemoveFunnel | snap the funnel into its beaker |
| 6 | 06_ReadStartVolume | click the burette |
| 7 | 07_PipetteAcid | POI close-up: drag the pipette over the flask, turn it upright (Q/E); 25 mL runs in |
| 8 | 08_AddIndicator | click the phenolphthalein bottle (it tips over the flask and back) |
| 9 | 09_FlaskOnStirrer | snap the flask onto the stirrer under the burette (**pre**) |
| 10 | 10_AddStirBar | snap the stir bar into the flask (**pre**, the step right before the trigger) |
| 11 | **11_StirrerOn (trigger)** | click the rocker switch: light on, stir bar spins; the 3 s surprise hold follows |
| 12 | 12_OpenStopcock | click the stopcock (**post**): NaOH drips for 6 s, burette falls to 24.80 mL, flask turns faint pink |
| 13 | 13_CloseStopcock | click the stopcock again; it can't be clicked until the pink shows |
| 14 | 14_ReadFinalVolume | click the burette |
| 15 | 15_RecordResult | click the notebook: start 0.50, final 24.80, used 24.30 mL |

Surprise: `StirBar` (Blender clip via `SurpriseRig`): jumps 5.5 cm, flips end over end, small bounce, 2.0 s, ends at rest. No colour change.

Please check in the Scene view: the bottle and indicator pour poses, the funnel seat depth, and whether the stir bar's flip
clips the flask wall. The stirrer sits on the stand's base plate and has no collider.
