using UnityEngine;

/// <summary>
/// The routine behaviour of the pump station that both study groups see: gauge readings follow the valves and
/// the pump, and the sight-glass paddle spins with flow. Numbers are a simple model of a small end-suction pump
/// on a flooded suction, not a simulation.
/// </summary>
public class PumpStationController : MonoBehaviour
{
    [Header("Parts")]
    [SerializeField] private ValveHandwheel suctionValve;
    [SerializeField] private ValveHandwheel dischargeValve;
    [SerializeField] private GaugeNeedle suctionGauge;
    [SerializeField] private GaugeNeedle dischargeGauge;
    [SerializeField] private SpinController flowPaddle;
    [SerializeField] private AudioSource motorHum;

    [Header("Readings (psi)")]
    [Tooltip("Suction pressure from the supply tank once the suction valve is open.")]
    [SerializeField] private float staticSuctionPsi = 4f;
    [Tooltip("Suction pressure while pumping with the discharge open (a little lower from flow losses).")]
    [SerializeField] private float runningSuctionPsi = 2f;
    [Tooltip("Discharge pressure with the pump running against a closed discharge valve.")]
    [SerializeField] private float shutoffPsi = 62f;
    [Tooltip("Discharge pressure with the pump running and the discharge valve fully open.")]
    [SerializeField] private float fullFlowPsi = 30f;
    [SerializeField] private float maxPaddleDegreesPerSecond = 900f;

    public bool Running { get; private set; }

    /// <summary>The discharge reading the log sheet records, rounded like a person reads a dial.</summary>
    public int DischargeReading => Mathf.RoundToInt(dischargeGauge != null ? dischargeGauge.Target : 0f);
    public int SuctionReading => Mathf.RoundToInt(suctionGauge != null ? suctionGauge.Target : 0f);

    private void Start()
    {
        if (flowPaddle != null)
        {
            flowPaddle.speed = 0f;
            flowPaddle.StartSpinning();
        }
    }

    public void StartPump()
    {
        Running = true;
        if (motorHum != null) motorHum.Play();
    }

    public void StopPump()
    {
        Running = false;
        if (motorHum != null) motorHum.Stop();
    }

    private void Update()
    {
        float suctionOpen = suctionValve != null ? suctionValve.Openness : 1f;
        float dischargeOpen = dischargeValve != null ? dischargeValve.Openness : 0f;
        bool pumping = Running && suctionOpen > 0.5f;
        float flow = pumping ? dischargeOpen : 0f;

        float suction = Mathf.Lerp(staticSuctionPsi, runningSuctionPsi, flow) * suctionOpen;
        float discharge = pumping ? Mathf.Lerp(shutoffPsi, fullFlowPsi, Mathf.Sqrt(dischargeOpen)) : suction;

        if (suctionGauge != null) suctionGauge.Target = suction;
        if (dischargeGauge != null) dischargeGauge.Target = discharge;

        if (flowPaddle != null)
            flowPaddle.speed = Mathf.MoveTowards(flowPaddle.speed, flow * maxPaddleDegreesPerSecond, 600f * Time.deltaTime);
    }
}
