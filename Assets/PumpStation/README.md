# Pump & Valve Station (lab 1)

Everything for this lab lives in `Assets/PumpStation/`, except the scene, which is `Assets/Scenes/PumpStation.unity`. Lighting is **not** baked.

## How to build the scene

In Unity: **Tools > Pump Station > Build Scene**. It:

1. Copies `Assets/Scenes/MttAssay.unity` to `Assets/Scenes/PumpStation.unity` (MttAssay itself is not touched). All scenes live in `Assets/Scenes`.
2. Removes the MTT props, snap zones and steps. It keeps the player, managers, UI panel, garden loader, XR/network setup, lights and the two LabRoom shells.
3. Clears the copied MttAssay lighting data, so no old baked shadows show (nothing is baked).
4. Puts the PumpRig models together into a station, placed in the middle of the room the player starts in. The player is moved to face it.
5. Adds the 16 steps and wires the walk-in zone, the snap zones, the POI close-up and every click. It borrows MttAssay's snap-zone ghost material, particles and sound, and points the kept `POI` prefab at the discharge gauge.
6. Adds `PumpStation` to Build Settings and to `Resources/StudyConfig.asset` (trigger `09_StartPump`, target `PumpBody`).

**Rebuilding replaces manual edits** to `PumpStation.unity`. Save changes in the builder before running it again.

## Folder contents

| Path | What it is |
|---|---|
| `Editor/PumpStationSceneBuilder.cs` | The menu item that builds the scene |
| `Scripts/StepClickTarget.cs` | Makes a part clickable, with a different action per step. A click does nothing outside its steps. |
| `Scripts/PoiAlignedSnap.cs` | Shared by both labs. Runs a POI close-up fitting task: moves the POI plane to the part's snap point, opens the snap zone only while the part is turned the right way, and ends the close-up when it snaps. |
| `Scripts/ValveHandwheel.cs` | Handwheel valve with an openness from 0 to 1. Valve A: 3 s closed to open. Valve B: 5 s ("slowly"). |
| `Scripts/GaugeNeedle.cs` | Gauge needle that follows a psi value, at 270° for 0–100 psi. This is the shared `GaugeNeedle` from the build guide C1. |
| `Scripts/PrimingVent.cs` | Air cock: the handle turns open, water shows at the spout, then it closes |
| `Scripts/PushButtonPress.cs` | Start/Stop button press motion |
| `Scripts/PumpStationController.cs` | Routine behavior both groups see: gauge readings and the sight-glass paddle speed |
| `Scripts/PumpLogSheet.cs` | Writes the reading into row 1 of the clipboard log when the player records it |
| `Materials/` | Created by the builder: concrete plinth, steel posts, tank, desk, yellow valve tags, water |
| `Assets/Scenes/PumpStation.unity` | Created by the builder (kept with the other scenes, not in this folder) |

## Layout (as the player faces it)

- **Center:** the pump and motor on a 30 cm concrete plinth. The shaft runs left to right, with the suction end on the right.
- **Right:** suction line. Pump, then the gauge spool with the **suction gauge**, then **valve A**, then a 1 m spool to a blue supply tank. A post supports the spool.
- **Above and left:** discharge line. It rises 250 mm, turns left through an elbow, then runs through the gauge spool with the **discharge gauge**, **valve B**, the **sight flow indicator**, a 500 mm spool, an elbow, and a drop to the floor.
- **Far left:** the Start/Stop station on a post.
- **Front right:** a desk with the log clipboard and the yellow VALVE B tag. The drip tray is on the floor beside the desk.
- **Discharge gauge** starts lying on its back on top of the discharge pipe (the 500 mm spool after the sight glass), at the depth of its tap, so it can be fitted in the close-up.
- **Clipboard hook:** a small peg on the control post, 0.9 m up. The clipboard hangs there with its page toward the player.
- **Tags:** yellow tags label "VALVE A SUCTION", "SUCTION" and "DISCHARGE". The "VALVE B DISCHARGE" tag starts on the desk; the player hangs it in step 4.

## Steps

All steps use completeType **Instant**, as MTT does, and each step's arrow points at its part.

| # | GameObject | Interaction | Player action | What happens |
|---|---|---|---|---|
| 1 | `01_WalkToPumpStation` | Walk-in (`TriggerEnterStep`) | Walk into the zone in front of the station | Completes on the player's collider |
| 2 | `02_InspectSuctionGauge` | Click | Click the suction gauge | Completes |
| 3 | `03_FitDischargeGauge` | **POI: grab, move, rotate** (`PlanarInteractionStep` + `PoiAlignedSnap`) | The view moves to a close-up. Drag the gauge from the pipe to the empty tap, turn it with Q/E so the stem points down, let go | The zone only takes the gauge while it is upright; the ghost shows when it is lined up. Snaps, and the close-up ends. |
| 4 | `04_TagDischargeValve` | Grab and snap | Hang the VALVE B tag above valve B | Snaps |
| 5 | `05_OpenSuctionValve` | Click | Click valve A | Wheel turns 3 times (fully open). Completes when it stops. The suction gauge rises to 4 psi. |
| 6 | `06_CheckDischargeValve` | Click | Click valve B | Completes (valve stays closed) |
| 7 | `07_PlaceDripTray` | Grab and snap | Set the drip tray on the floor in front of the pump, under the vent cock | Snaps |
| 8 | `08_PrimePump` | Click | Click the vent cock on top of the pump | Handle turns, water shows, handle closes. Completes after that. |
| 9 | **`09_StartPump` (trigger)** | Click | Click green START | Button presses, pump runs, discharge gauge climbs to 62 psi (shutoff). Completes on the click. The study's 3 s surprise hold follows. |
| 10 | `10_OpenDischargeValve` | Click | Click valve B | Wheel turns 1.5 times over 2.5 s (half open). Discharge drops to about 39 psi and the sight-glass paddle spins. Completes when the wheel stops. |
| 11 | `11_ReadDischargeGauge` | Click | Click the discharge gauge | Completes |
| 12 | `12_HangClipboard` | Grab and snap | Hang the log clipboard on the hook on the control post | Snaps |
| 13 | `13_RecordReading` | Click | Click the clipboard | Writes time, suction psi, discharge psi, "OK" and "ME" into row 1, then completes |
| 14 | `14_StopPump` | Click | Click red STOP | Pump stops, gauges fall, paddle slows |
| 15 | `15_CloseDischargeValve` | Click | Click valve B | Valve closes, then completes |
| 16 | `16_CloseSuctionValve` | Click | Click valve A | Valve closes, then completes |

Surprise window: pre = 08 (prime), trigger = 09 (Start), post = 10 (open valve B slowly). The window is the same three actions as before; only the numbers moved. The step before the window (07, drip tray) is a grab-and-snap, so it is easy to tell apart from priming in the recall quiz.

### How the POI close-up works

It reuses the MTT lab's POI setup: the builder keeps MttAssay's `POI` prefab and points it at the discharge gauge (Q/E turn about the view axis, plane faces the player). Step 03 is a `PlanarInteractionStep` (Custom, NoEnd, begins the POI) with a camera spot about 0.95 m in front of the pipe. `PoiAlignedSnap` moves the POI plane to the tap, opens the zone only while the gauge is upright (within 15°), and ends the close-up 0.35 s after it snaps. The gauge is wrapped in a `DischargeGauge` root that is turned only about the vertical, so Q/E turn it in the view plane; the model is its `DischargeGauge_Model` child. When picked up, it turns upside down; the player turns it the right way up.

## Simulation notes

The pump uses `ValveHandwheel` for the two valves and `PrimingVent` for the air cock. The paddle uses `SpinController`. Stopping the pump and closing the two valves are three separate actions.

### Surprise and study flow

Pressing Start at `09_StartPump` triggers the event. In the surprise condition, `PumpSurprise.fbx` animates the pump, motor and air cock together. The pipes stay fixed, so a small gap can appear at the flanges during the hop. Both conditions use the same step titles and instructions.

The question bank is in `Assets/Resources/StudyQuestions/PumpStation.json`. The study manager controls the transition after step 16.

### Simulated readings

- `PumpStationController` uses 4 psi for static suction and 2 psi with flow. Discharge ranges from 62 psi at shutoff to 30 psi with the valve fully open.
- `PumpLogSheet` uses the sample entries “OK” for flow and “ME” for initials.

### Checks after a rebuild

- Confirm that the player starts outside the walk-in trigger and has a clear path to the station. Check the desk, tray, hook and pipe fittings for clipping. The builder records positions in `BuildLog.txt`.
- Check the gauge camera at `03_FitDischargeGauge/POIView`, the Q/E rotation direction and the panel anchors. Check the tag labels and clipboard entries at the target resolution.
- Confirm that increasing pressure moves the needles clockwise, opening the handwheels turns them counterclockwise from above and both buttons move inward.
- The drip tray rests on the floor with `floorCollision` disabled. Check that each snap zone has an `onSnapParticlePrefab` assigned.
