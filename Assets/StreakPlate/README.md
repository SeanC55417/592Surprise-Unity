# Streak Plate / Aseptic Technique (lab 8 in the build guide)

**Build:** Tools > Labs > Build Streak Plate. It copies MttAssay into `Assets/Scenes/StreakPlate.unity`, puts the kit on one bench, wires the 16 steps and writes the StudyConfig entry (trigger `06_LightBurner`, target `PetriLid`). Running it again rebuilds the scene and loses any hand edits. Lighting is not baked.

**Models:** `Assets/Models/StreakPlate` (one atlas, `StreakLab`). The surprise clip animates `SurpriseHop`.

**Code:** there is no lab-specific runtime script. The builder (`Editor/StreakPlateSceneBuilder.cs`) uses LabSceneKit and these existing scripts: StepClickTarget, TriggerEnterStep (loop tip or towel entering a zone), PoiAlignedSnap, PushButtonPress, PourAction (for lifting and replacing the lids), HingeController and SurpriseAnimation/SurpriseRig. Glow, flame, streaks and the label are all SetActive toggles.

## Steps

| # | GameObject | Type | Player action |
|---|---|---|---|
| 1 | `01_WalkToBench` | Walk-in | Walk up to the bench |
| 2 | `02_SprayBench` | Click | Spray 70% ethanol: the bench looks wet |
| 3 | `03_WipeBench` | Move into zone | Wipe the wet area with the paper towel |
| 4 | `04_LabelPlate` | Click | Click the fresh plate: a label appears on its edge |
| 5 | `05_SetUpBurner` | Grab + snap | Put the Bunsen burner in the middle of the bench (**pre-step**) |
| 6 | **`06_LightBurner`** | Click | Click the striker: the flame appears. **Trigger** |
| 7 | `07_FlameLoop` | Move into zone | Hold the loop in the flame: the wire glows red (**post-step**) |
| 8 | `08_OpenSourcePlate` | Click | Lift the source plate's lid (the loop cools) |
| 9 | `09_PickColony` | Move into zone | Touch the loop to the large colony |
| 10 | `10_CloseSourcePlate` | Click | Put the source lid back |
| 11 | `11_OpenFreshPlate` | Click | Lift the fresh plate's lid |
| 12 | `12_StreakQuadrant1` | Move into zone | Streak quadrant 1 |
| 13 | `13_FlameLoopAgain` | Move into zone | Flame the loop again |
| 14 | `14_StreakQuadrants2to4` | Move into zone | Streak quadrants 2–4 |
| 15 | `15_CloseFreshPlate` | Click | Put the fresh lid back |
| 16 | `16_IncubatePlate` | POI close-up | The incubator door opens. Drag the plate in and turn it upside down with Q/E |

**Surprise:** the fresh plate's lid pops up 8–10 cm, does one coin-flip, lands, wobbles ±3° and rests (frames 0–60 at 30 fps). At the trigger the lid is closed on the plate, so it ends exactly where it started.

## Checks still needed in Unity
1. **The zone steps on PC:** the held loop has to reach small zones (flame 4 cm, colony 2.5 cm, quadrants 3.5 cm). If they're too hard to hit while holding the loop, make the boxes bigger in `Touch(...)` calls.
2. **The incubator door** opens +100° about up. If it swings into the incubator, use −100. The POI close-up view (`POIView` under step 16) is a guess.
3. **Lids are see-through** (StreakLabGlass). The atlas colour is ignored on them.
4. **The streak pattern** is a simple zigzag per quadrant. Quadrant 2–4 completes on reaching the quadrant 3 zone.
