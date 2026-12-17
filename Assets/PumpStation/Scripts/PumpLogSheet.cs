using UnityEngine;

/// <summary>Writes the first row of the pump log when the player records the reading.</summary>
public class PumpLogSheet : MonoBehaviour
{
    [SerializeField] private PumpStationController station;
    [SerializeField] private TMPro.TMP_Text timeCell;
    [SerializeField] private TMPro.TMP_Text suctionCell;
    [SerializeField] private TMPro.TMP_Text dischargeCell;
    [SerializeField] private TMPro.TMP_Text flowCell;
    [SerializeField] private TMPro.TMP_Text initialsCell;
    [SerializeField] private string flowText = "OK";
    [SerializeField] private string initialsText = "ME";

    private void Awake()
    {
        SetCells(false);
    }

    public void RecordReading()
    {
        if (timeCell != null) timeCell.text = System.DateTime.Now.ToString("HH:mm");
        if (suctionCell != null && station != null) suctionCell.text = station.SuctionReading.ToString();
        if (dischargeCell != null && station != null) dischargeCell.text = station.DischargeReading.ToString();
        if (flowCell != null) flowCell.text = flowText;
        if (initialsCell != null) initialsCell.text = initialsText;
        SetCells(true);
    }

    private void SetCells(bool visible)
    {
        foreach (TMPro.TMP_Text cell in new[] { timeCell, suctionCell, dischargeCell, flowCell, initialsCell })
        {
            if (cell != null) cell.gameObject.SetActive(visible);
        }
    }
}
