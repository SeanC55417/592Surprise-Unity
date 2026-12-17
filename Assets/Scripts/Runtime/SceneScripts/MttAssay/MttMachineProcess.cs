using System;
using System.Collections;
using System.Collections.Generic;
using LiquidVolumeFX;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>Runs the existing prepper rig, or a compressed incubation/reader cycle.</summary>
public class MttMachineProcess : MonoBehaviour
{
    public enum Operation { SeedAndTreat, AddXtt, IncubateOvernight, ActivateXtt, ReadPlate, DiluteExtracts, SeedCellsAndTreat }

    public Button runButton;
    public TMP_Text statusText;
    public Image progress;
    public Animator animator;
    public Transform arm;
    public Transform tray;
    public AnimationClip multiArm, multiSlide, singleArm, singleSlide;
    public List<GrabbableObject> lockedObjects = new();
    public List<SnapZoneNew> loadingZones = new();
    public List<SnapZonePair> movingPlates = new();
    [Min(0.1f)] public float animationSpeed = 3f;
    [Min(0.1f)] public float incubationSeconds = 8f;
    [Tooltip("Plates whose wells fill during runs. Left empty, Awake uses the first two moving plates " +
             "(cell plate, then dilution plate, as Apply Protocol Fixes lists them), or the first locked object.")]
    public GameObject cellPlate, dilutionPlate;

    public bool HasStarted { get; private set; }
    public bool IsComplete { get; private set; }
    public bool IsRunning { get; private set; }
    private bool armed;
    private Operation operation;
    private Vector3 armPosition, trayPosition;
    private Quaternion armRotation, trayRotation;
    private readonly Dictionary<GrabbableObject, bool> equipBeforeRun = new();
    private Transfer transfer;

    private void Awake()
    {
        if (arm) { armPosition = arm.localPosition; armRotation = arm.localRotation; }
        if (tray) { trayPosition = tray.localPosition; trayRotation = tray.localRotation; }
        // runButton is meant to be the machine's own button, which may serve other steps too,
        // so it is never disabled here; StartRun ignores presses unless a step has armed the machine.
        if (runButton) runButton.onClick.AddListener(StartRun);
        if (!cellPlate) cellPlate = movingPlates.Count > 0 ? movingPlates[0].objectToSnap
            : lockedObjects.Count > 0 && lockedObjects[0] ? lockedObjects[0].gameObject : null;
        if (!dilutionPlate && movingPlates.Count > 1) dilutionPlate = movingPlates[1].objectToSnap;
        if (animator && !animator.GetComponent<MttAnimationEventRelay>() && !animator.GetComponent<MttMachineProcess>())
            animator.gameObject.AddComponent<MttAnimationEventRelay>();
    }

    public void Arm(Operation nextOperation)
    {
        operation = nextOperation;
        HasStarted = IsComplete = false;
        armed = true;
        if (progress) progress.fillAmount = 0;
        if (statusText) statusText.text = "Ready";
    }

    public void StartRun()
    {
        if (!armed || IsRunning) return;
        armed = false;
        HasStarted = IsRunning = true;
        foreach (var item in lockedObjects)
        {
            item.EnableGrab(false);
            equipBeforeRun[item] = item.canEquip;
            item.EnableEquip(false);
            if (item.rb) item.rb.isKinematic = true;
        }
        foreach (var zone in loadingZones) zone.SnapZoneActive = false;
        StartCoroutine(Run());
    }

    private IEnumerator Run()
    {
        switch (operation)
        {
            case Operation.SeedAndTreat:
                yield return AnimatePair(true, "Preparing two-fold extract dilutions", DiluteTransfer);
                yield return AnimatePair(false, "Seeding the cell plate", SeedTransfer);
                yield return AnimatePair(false, "Adding diluted treatments and controls", TreatTransfer);
                break;
            case Operation.DiluteExtracts:
                yield return AnimatePair(true, "Making two-fold serial dilutions of each extract", DiluteTransfer);
                break;
            case Operation.SeedCellsAndTreat:
                yield return AnimatePair(false, "Seeding cells from the reservoir", SeedTransfer);
                yield return AnimatePair(false, "Adding diluted treatments and controls", TreatTransfer);
                break;
            case Operation.AddXtt:
                yield return AnimatePair(false, "Adding XTT to the treated cells", XttTransfer);
                break;
            case Operation.IncubateOvernight:
                yield return Wait(incubationSeconds, "Incubating", 24, "h");
                break;
            case Operation.ActivateXtt:
                yield return Wait(incubationSeconds, "XTT activation", 60, "min", ActivateTransfer());
                break;
            case Operation.ReadPlate:
                yield return Wait(3, "Reading OD 490 nm", 0, "");
                yield return Wait(3, "Reading OD 630 nm", 0, "");
                break;
        }
        ResetRig();
        FollowPlates();
        // Grab is restored by the next step's events; equip (the PC carry) has no such hook.
        foreach (var pair in equipBeforeRun) pair.Key.EnableEquip(pair.Value);
        equipBeforeRun.Clear();
        IsRunning = false;
        IsComplete = true;
        if (statusText) statusText.text = "Cycle complete";
        if (progress) progress.fillAmount = 1;
    }

    private IEnumerator AnimatePair(bool serial, string label, Func<Transfer> makeTransfer)
    {
        ResetRig();
        for (int layer = 1; layer <= 4; layer++) animator.SetLayerWeight(layer, 0);
        int first = serial ? 3 : 1;
        animator.SetLayerWeight(first, 1);
        animator.SetLayerWeight(first + 1, 1);
        animator.speed = animationSpeed;
        animator.Play("Run", first, 0);
        animator.Play("Run", first + 1, 0);
        float duration = Mathf.Max(serial ? singleArm.length : multiArm.length,
            serial ? singleSlide.length : multiSlide.length) / animationSpeed;
        yield return Wait(duration, label, 0, "", makeTransfer());
    }

    private IEnumerator Wait(float seconds, string label, float simulatedDuration, string unit, Transfer phase = null)
    {
        transfer = phase;
        float elapsed = 0;
        while (elapsed < seconds)
        {
            float fraction = Mathf.Clamp01(elapsed / seconds);
            phase?.Progress(fraction);
            if (progress) progress.fillAmount = fraction;
            if (statusText) statusText.text = simulatedDuration > 0
                ? $"{label}: {simulatedDuration * fraction:0}/{simulatedDuration:0} {unit} (time lapse)"
                : $"{label} - {fraction:P0}";
            yield return null;
            elapsed += Time.deltaTime;
        }
        phase?.Finish();
        transfer = null;
    }

    // Animation Events named Aspirate and Dispense on the prepper clips (relayed by MttAnimationEventRelay) take
    // over from the timer: each one moves the liquid by one column. Whatever is left happens when the pass ends.
    public void Aspirate() { if (IsRunning) transfer?.Step(true); }
    public void Dispense() { if (IsRunning) transfer?.Step(false); }

    /// <summary>One pass of the prepper: liquid drawn from the sources and put in the wells, each as a 0-1 amount.</summary>
    private sealed class Transfer
    {
        private readonly Action<float> draw, dispense;
        private int aspirates, dispenses;
        private bool eventDriven;

        public Transfer(Action<float> draw, Action<float> dispense) { this.draw = draw; this.dispense = dispense; }

        public void Progress(float fraction)
        {
            if (eventDriven) return;
            draw?.Invoke(fraction);
            dispense?.Invoke(fraction);
        }

        public void Step(bool aspirate)
        {
            eventDriven = true;
            if (aspirate) draw?.Invoke(Mathf.Min(1, ++aspirates / (float)WellPlateFill.Columns));
            else dispense?.Invoke(Mathf.Min(1, ++dispenses / (float)WellPlateFill.Columns));
        }

        public void Finish()
        {
            draw?.Invoke(1);
            dispense?.Invoke(1);
        }
    }

    private static int ColumnsAt(float fraction) => Mathf.CeilToInt(fraction * WellPlateFill.Columns);

    private Transfer DiluteTransfer()
    {
        var plate = Wells(dilutionPlate);
        plate?.SetColors(Dilution);
        plate?.SetLevel(0.55f);
        return new Transfer(Drain(false, 0.15f), f => plate?.ShowColumns(ColumnsAt(f)));
    }

    private Transfer SeedTransfer()
    {
        var plate = Wells(cellPlate);
        plate?.SetColors((_, _) => Medium);
        plate?.SetLevel(0.3f);
        return new Transfer(null, f => plate?.ShowColumns(ColumnsAt(f)));
    }

    private Transfer TreatTransfer()
    {
        var cells = Wells(cellPlate);
        var dilutions = Wells(dilutionPlate);
        return new Transfer(f => dilutions?.SetLevel(Mathf.Lerp(0.55f, 0.4f, f)),
            f => cells?.SetLevel(Mathf.Lerp(0.3f, 0.55f, f)));
    }

    private Transfer XttTransfer()
    {
        var plate = Wells(cellPlate);
        return new Transfer(Drain(true, 0.3f), f =>
        {
            int columns = ColumnsAt(f);
            plate?.SetColors((_, column) => column < columns ? XttMix : Medium);
            plate?.SetLevel(Mathf.Lerp(0.55f, 0.65f, f));
        });
    }

    // Viable cells turn XTT orange, so each well ends up showing the reading the plate reader will report.
    private Transfer ActivateTransfer()
    {
        var plate = Wells(cellPlate);
        return new Transfer(null, f => plate?.SetColors((row, column) => Color.Lerp(XttMix, Activated(row, column), f)));
    }

    /// <summary>Lowers the liquid in the locked bottles: the XTT bottle, or every other bottle (the extracts).</summary>
    private Action<float> Drain(bool xtt, float amount)
    {
        var bottles = new List<LiquidVolume>();
        foreach (var item in lockedObjects)
        {
            if (!item || item.gameObject == cellPlate || item.gameObject == dilutionPlate) continue;
            // Apply Protocol Fixes names the XTT bottle "XTT Solution".
            if (item.name.Contains("XTT") != xtt) continue;
            var liquid = item.GetComponentInChildren<LiquidVolume>(true);
            if (liquid) bottles.Add(liquid);
        }
        var start = bottles.ConvertAll(b => b.level);
        return f =>
        {
            for (int i = 0; i < bottles.Count; i++)
                if (bottles[i]) bottles[i].level = Mathf.Max(0, start[i] - amount * f);
        };
    }

    // Plate map from the protocol: rows A-B Bark, C-D Fruit, E-F Leaf, G doxorubicin, H DMSO;
    // column 1 is 10 mg/mL, halving across the plate.
    private static readonly Color[] RowStock =
    {
        new(0.45f, 0.25f, 0.1f), new(0.45f, 0.25f, 0.1f), new(0.6f, 0.15f, 0.3f), new(0.6f, 0.15f, 0.3f),
        new(0.25f, 0.45f, 0.12f), new(0.25f, 0.45f, 0.12f), new(0.8f, 0.1f, 0.1f), new(0.93f, 0.95f, 0.97f)
    };
    private static readonly Color Clear = new(0.93f, 0.95f, 0.97f), Medium = new(0.95f, 0.55f, 0.6f),
        XttMix = new(1f, 0.75f, 0.45f), NoFormazan = new(1f, 0.92f, 0.6f), Formazan = new(0.9f, 0.35f, 0.05f);
    // OD490 - OD630 from the protocol's plate map, one row per treatment (A-B, C-D and E-F repeat).
    private static readonly float[][] ExpectedOd =
    {
        new[] { 0.23f, 0.24f, 0.32f, 0.44f, 0.52f, 0.63f, 0.67f, 0.78f, 0.89f, 0.92f, 0.95f, 0.99f },
        new[] { 0.94f, 0.95f, 0.96f, 0.97f, 0.97f, 0.97f, 0.98f, 0.99f, 0.99f, 0.99f, 0.99f, 0.99f },
        new[] { 0.42f, 0.44f, 0.56f, 0.63f, 0.74f, 0.89f, 0.92f, 0.93f, 0.96f, 0.99f, 0.99f, 0.99f },
        new[] { 0.12f, 0.13f, 0.22f, 0.23f, 0.34f, 0.44f, 0.55f, 0.62f, 0.74f, 0.85f, 0.96f, 0.99f },
        new[] { 0.99f, 0.99f, 1f, 0.99f, 0.99f, 0.99f, 1f, 0.99f, 1f, 0.99f, 1f, 0.99f }
    };

    // Dilutions fade with log concentration so all twelve columns read as a gradient.
    private static Color Dilution(int row, int column) => Color.Lerp(Clear, RowStock[row], 1 - column / 12f);
    private static Color Activated(int row, int column) =>
        Color.Lerp(NoFormazan, Formazan, Mathf.InverseLerp(0.1f, 1f, ExpectedOd[row < 6 ? row / 2 : row - 3][column]));

    private static WellPlateFill Wells(GameObject plate)
    {
        if (!plate) return null;
        return plate.TryGetComponent(out WellPlateFill fill) ? fill : plate.AddComponent<WellPlateFill>();
    }

    private void LateUpdate() { if (IsRunning) FollowPlates(); }

    private void FollowPlates()
    {
        foreach (var pair in movingPlates)
            if (pair.snapZone.SnappedObject && pair.snapZone.SnappedObject.gameObject == pair.objectToSnap)
                pair.objectToSnap.transform.SetPositionAndRotation(pair.snapZone.snapPoint.position,
                    pair.snapZone.snapPoint.rotation);
    }

    private void ResetRig()
    {
        if (animator)
        {
            for (int layer = 1; layer < animator.layerCount; layer++)
            {
                animator.SetLayerWeight(layer, 0);
                animator.Play("Idle", layer, 0);
            }
            animator.Update(0);
        }
        if (arm) arm.SetLocalPositionAndRotation(armPosition, armRotation);
        if (tray) tray.SetLocalPositionAndRotation(trayPosition, trayRotation);
    }

    private void OnDestroy() { if (runButton) runButton.onClick.RemoveListener(StartRun); }
}
