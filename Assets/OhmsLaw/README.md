# Ohm's Law Circuit (lab 7)

Build: **Tools > Labs > Build Ohm's Law** (rebuilds `Assets/Scenes/OhmsLaw.unity` from MttAssay each time; hand edits are lost).
Models: `Assets/Models/OhmsLaw/` (one shared atlas, `OhmsLaw_BaseColor/_AO.png`).
No Ohm's-law runtime script: StepClickTarget, HingeController, MeterDisplay, PourAction (used as a mover),
PoiAlignedSnap, SurpriseAnimation + SurpriseRig and SetActive bindings do everything. The worksheet reuses the
shared `LabNotebook` model (Assets/Models/LabShared).

Circuit: 6 V supply -> 100 ohm resistor -> 6 V bulb. Readings: 4.00 V across R, 40.0 mA, R = 100 ohm.

| # | Step | Interaction |
|---|---|---|
| 1 | `01_WalkToBench` | walk-in |
| 2 | `02_PlaceResistor` | grab and snap |
| 3 | `03_FitBulb` | POI close-up: drag, turn with Q/E, drop |
| 4 | `04_ConnectRedLead` | grab and snap |
| 5 | `05_ConnectBlackLead` | grab and snap |
| 6 | `06_SetDialToV` (pre) | click the meter dial |
| 7 | **`07_PowerOn` (trigger)** | click the rocker; bulb glows, supply shows 6.0 |
| 8 | `08_MeasureVoltage` (post) | grab the probes and snap them on the resistor; meter settles to 4.00 V |
| 9 | `09_ReadVoltage` | click the meter display |
| 10 | `10_RecordVoltage` | click the worksheet (cover opens, row appears) |
| 11 | `11_SetDialToMA` | click the dial again |
| 12 | `12_ProbesInSeries` | click the probes; they move to the A sockets, meter settles to 40.0 mA |
| 13 | `13_ReadCurrent` | click the meter display |
| 14 | `14_RecordCurrent` | click the worksheet |
| 15 | `15_PowerOff` | click the rocker |

**Surprise** (target `BulbGlass`, Blender clip `Surprise`, 2 s): the bulb hops twice in its holder; the builder adds
red, green, blue and purple flashes (frames 6-45) to a copy of the clip (`Assets/OhmsLaw/BulbSurprise.anim`). It ends
at the routine state: bulb in its holder glowing white.

**Please check:** hinge directions (dial should turn clockwise, notebook cover should open away from the bench),
TMP text sizes on the supply and meter displays, and the close-up camera spot (`POIView` under step 03).
The probe "pair" is held in one clip so it can be moved as one part; real probes are separate.
