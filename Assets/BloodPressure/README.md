# Blood-Pressure Check (lab 9)

Build: **Tools > Labs > Build Blood Pressure** (rebuilds `Assets/Scenes/BloodPressure.unity` from MttAssay each time).
Models: `Assets/Models/BloodPressure/`. The table, chair and seated mannequin are one
mesh (`ExamStation`) with the right arm as a child that swings up. The chart reuses the shared `LabNotebook` model (Assets/Models/LabShared).
Only lab script: `Scripts/CuffPressure.cs` (pump to 160, slow fall at 4 mmHg/s, soft heartbeat taps between 120 and 80,
clicks on the gauge only count once the first tap / the silence could have been heard).

| # | Step | Interaction |
|---|---|---|
| 1 | `01_WalkToPatient` | walk-in |
| 2 | `02_ReadChart` | click the chart (cover opens) |
| 3 | `03_PlacePillow` | grab from the side table and snap |
| 4 | `04_RestArm` | click the arm; it swings up onto the pillow |
| 5 | `05_WrapCuff` | POI close-up: drag the cuff onto the upper arm, turn with Q/E |
| 6 | `06_CloseValve` | click the valve screw |
| 7 | `07_PutOnStethoscope` | click the headset |
| 8 | `08_PlaceBell` (pre) | grab and snap the bell on the inner elbow |
| 9 | **`09_PumpCuff` (trigger)** | click the bulb; gauge climbs to 160 |
| 10 | `10_OpenValve` (post) | click the valve; pressure starts falling |
| 11 | `11_NoteSystolic` | click the gauge after the first tap (120) |
| 12 | `12_NoteDiastolic` | click the gauge after the taps stop (80) |
| 13 | `13_DeflateCuff` | click the valve |
| 14 | `14_RemoveCuff` | click the cuff; it goes back on the table |
| 15 | `15_RecordReading` | click the chart ("BP 120 / 80 mmHg") |

**Surprise** (target `Cuff`, Blender clip `Surprise`, 2 s): the cuff puffs up to about 1.6x like a balloon, wobbles and
shrinks back with a small overshoot. The mannequin never reacts. It ends at the routine pose.

**Please check:** the arm swing direction (it starts 50 degrees down), the gauge needle direction (clockwise as the
pressure rises), the tap sound volume, and the close-up camera spot (`POIView` under step 05). Steps 11-12 take about
10 s each, by design, since the pressure falls at a realistic rate.
