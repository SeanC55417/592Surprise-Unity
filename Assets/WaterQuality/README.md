# Water-Quality Testing (lab 10)

The builder is in `Assets/WaterQuality/Editor/`. The scene is `Assets/Scenes/WaterQuality.unity`, the models are in `Assets/Models/WaterQuality/`, and the questions are in `Assets/Resources/StudyQuestions/WaterQuality.json`. Lighting is not baked.

**There is no runtime script just for this lab.** It uses shared scripts only:
- `StepClickTarget`, `PoiAlignedSnap` and `PushButtonPress` (from PumpStation)
- `MeterDisplay` and `PourAction` (from `Scripts/Runtime/LabShared`, new and usable by any lab)
- `SurpriseAnimation` and the editor's `SurpriseRig` (from Study)

## How to build the scene

In Unity, choose **Tools > Water Quality > Build Scene**. It:

1. Copies MttAssay and keeps the player, the managers, the UI, the POI prefab and the standard lab room.
2. Points the models at `Materials/WaterQuality.mat` (the shared atlas) and `WaterQualityGlass.mat`.
3. Puts a 1.9 m bench in the room, lays out the kit, and adds the 16 steps.
4. Adds the scene to Build Settings and to StudyConfig (trigger `09_ReadPh`, target `SurpriseFish`).
5. Writes `BuildLog.txt`.

Building again rebuilds the scene from scratch, so hand edits are lost.

## Steps

The three pours finish when the container returns to the bench. The probe and sample beaker become available when their steps begin.

| # | GameObject | Type | Player does |
|---|---|---|---|
| 1 | `01_WalkToBench` | Walk-in | Walks up to the bench |
| 2 | `02_CollectSample` | Dip (trigger) | Dips the sample bottle in the stream tank |
| 3 | `03_PourSample` | Snap, then pour | Holds the bottle over the sample beaker; it tips and fills the beaker |
| 4 | `04_RinseProbe` | Snap | Probe into the DI water beaker |
| 5 | `05_CalibratePh7` | Snap | Probe into the yellow pH 7 buffer |
| 6 | `06_PressCal` | Click | Presses CAL; the display shows "pH 7.00 CAL 1/2 OK" |
| 7 | `07_CalibratePh4` | Snap | Probe into the red pH 4 buffer; "CAL 2/2 OK" |
| 8 | `08_ProbeInSample` | Snap | **Pre step:** probe into the sample beaker |
| 9 | **`09_ReadPh`** | Click | **Trigger:** presses READ; the reading settles to pH 7.42 |
| 10 | `10_RecordPh` | Click | **Post step:** clicks the data sheet; "7.42" appears |
| 11 | `11_ReturnProbe` | Snap | Probe back in its holder |
| 12 | `12_StandTube` | POI close-up | Drags the turbidity tube to its holder and turns it upright with Q/E |
| 13 | `13_FillTube` | Snap, then pour | Holds the beaker over the tube; it fills to 38 cm |
| 14 | `14_ReadDepth` | Click | Clicks the tube |
| 15 | `15_RecordTurbidity` | Click | Clicks the data sheet; "38" appears |
| 16 | `16_DisposeSample` | Snap, then pour | Holds the beaker over the waste bucket; it empties |

## Surprise

A small cartoon fish sits inside the sample beaker, shrunk to nothing. In the surprise run, the Blender clip (60 frames, 2 s) makes it leap out of the sample, flip, and dive back in, with a splash ring at each end. It then shrinks away again, so both groups see the same beaker afterwards. It leaps straight up and lands back in the same beaker, away from the meter, so it never covers the reading. Nothing changes the reading, and there is no sound.

## Simulation assumptions and visual checks

1. **Positions:** the bench model is 0.9 m tall before room scaling. Check the panel anchor, close-up camera (`12_StandTube/POIView`) and pour positions after rebuilding.
2. **Pour direction:** containers tip to the right. If one tips the wrong way, change the angle sign in `Pour(...)` in the builder.
3. **Probe cable:** there isn't one. The probe is a free part.
4. **Curved labels:** the text on the sample bottle and the waste bucket bakes only partly. Flat labels look fine.
5. **Simulated readings.** The lab uses fixed values of pH 7.42 and 38 cm.
