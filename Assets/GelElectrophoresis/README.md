# Gel Electrophoresis (lab 7 in the build guide)

**Build:** Tools > Labs > Build Gel Electrophoresis. It copies MttAssay into `Assets/Scenes/GelElectrophoresis.unity`, puts the gel kit on one bench, wires the 16 steps and writes the StudyConfig entry (trigger `10_RunGel`, target `PowerSupply`). Running it again rebuilds the scene and loses any hand edits. Lighting is not baked.

**Models:** `Assets/Models/GelElectrophoresis` (one atlas, `GelLab`). The surprise clip animates `SurpriseHop`.

**Code:** there is no lab-specific runtime script. The builder (`Editor/GelElectrophoresisSceneBuilder.cs`) uses LabSceneKit and these existing scripts: StepClickTarget, PoiAlignedSnap, PushButtonPress, PourAction, MeterDisplay, HingeController and SurpriseAnimation/SurpriseRig. PourAction also does plain moves (the pipette to a well and back, the lid off, the dye front running), and an empty PourAction makes the tray grabbable again after the run.

## Steps

| # | GameObject | Type | Player action |
|---|---|---|---|
| 1 | `01_WalkToBench` | Walk-in | Walk up to the bench |
| 2 | `02_PlaceGel` | POI close-up | Drag the tray into the tank and turn it with Q/E until it's flat, wells at the black (−) end |
| 3 | `03_PourBuffer` | Click | Click the buffer bottle: it tilts over the tank and the buffer rises |
| 4 | `04_AttachTip` | Click | Click the tip box: a tip appears on the pipette |
| 5 | `05_LoadLadder` | Click | Click the gel: the pipette dips into well 1 and the well turns blue |
| 6 | `06_LoadSamples` | Click | Click the gel: wells 2–4 fill |
| 7 | `07_CloseLid` | Grab + snap | Put the lid on the tank |
| 8 | `08_ConnectBlackLead` | Grab + snap | Plug the black lead into the power supply |
| 9 | `09_ConnectRedLead` | Grab + snap | Plug the red lead in (**pre-step**) |
| 10 | **`10_RunGel`** | Click | Press Run. The display shows 120 V and bubbles rise from both electrodes. **Trigger** |
| 11 | `11_CheckBubbles` | Click | Click the tank to check the bubbles (**post-step**) |
| 12 | `12_WatchDyeFront` | 6 s time-lapse | The dye front moves three quarters of the way down the gel |
| 13 | `13_StopRun` | Click | Press Stop: the display shows 0 V and the bubbles stop |
| 14 | `14_RemoveLid` | Click | Click the lid: it lifts off and is set down behind the tank |
| 15 | `15_MoveGelToImager` | Grab + snap | Put the gel tray on the UV imager |
| 16 | `16_ViewBands` | Click | Flip the imager switch: the glass glows and the DNA bands show |

**Surprise (both groups get the same 3 s hold):** the power supply hops 5 cm with an 8° tilt, then hops 3 cm the other way and settles at rest. The clip is frames 0–66 at 30 fps. The leads ride on the power supply once they are plugged in, so they stay in their jacks.

## Checks still needed in Unity
1. **Directions:** the bottle's pour tilt (−110° about the bench's forward axis, so it tilts toward the tank), the Run/Stop buttons pressing inward, and the imager switch flipping 18°.
2. **POI:** the close-up camera spot (`POIView` under step 02) and its panel. The tray turns 90° when it's picked up. The zone only accepts it when it is flat with the wells to the left (15° tolerance).
3. **Clicking the gel** (steps 5–6) works through the tray's own collider. If the tank lid or a snap zone blocks the click, step 5 won't finish.
4. **The display text** (TextMeshPro on the power-supply screen) may need its font size or position adjusted.
5. **No cables.** The leads are plugs with short tails; nothing connects them to the lid.
6. **Bubbles** use URP's `ParticlesUnlit` material, at 60/s at the black electrode and 30/s at the red.
