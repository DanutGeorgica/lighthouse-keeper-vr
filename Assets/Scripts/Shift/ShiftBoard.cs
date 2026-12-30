
using System.Collections.Generic;
using System.Text;
using TMPro;
using UnityEngine;

/// <summary>
/// The keeper's chalkboard shift log.
///
/// During a shift: the shift number and one chalk box per boat
/// (O = guided, X = lost, _ = still to come).
/// After a shift: the full report at once.
///
/// All text goes into one TextMeshPro component on the slate; the
/// ShiftManager decides what to show.
/// </summary>
[DisallowMultipleComponent]
public class ShiftBoard : MonoBehaviour
{
    public enum BoatResult
    {
        Pending,
        Guided,
        Lost
    }

    [Header("References")]
    [SerializeField] private TMP_Text text;

    [Header("Colours")]
    [SerializeField] private Color chalkColor = new Color(0.92f, 0.91f, 0.86f, 0.92f);

    [SerializeField] private Color goodColor = new Color(0.72f, 0.95f, 0.70f, 0.95f);

    [SerializeField] private Color badColor = new Color(1f, 0.62f, 0.58f, 0.95f);

    [SerializeField] private Color faintColor = new Color(0.92f, 0.91f, 0.86f, 0.35f);

    private string lastContent;

    // =========================================================
    // PUBLIC API
    // =========================================================

    public void ShowProgress(
        int shiftNumber,
        IReadOnlyList<BoatResult> boats,
        int lost,
        int maxLost)
    {
        StringBuilder sb = new StringBuilder();

        sb.Append(Size(150, "CURRENT SHIFT")).Append('\n');
        sb.Append(Size(60, " ")).Append('\n');
        sb.Append(Size(80, "BOATS")).Append('\n');
        sb.Append(Size(130, Tally(boats))).Append('\n');
        sb.Append(Size(60, " ")).Append('\n');

        string lostLine = maxLost > 0 ? $"LOST  {lost} / {maxLost}" : $"LOST  {lost}";
        sb.Append(Size(85, lost > 0 ? Color(badColor, lostLine) : lostLine));

        SetContent(sb.ToString());
    }

    public void ShowReport(
        int shiftNumber,
        bool failed,
        int stars,
        IReadOnlyList<BoatResult> boats,
        int guided,
        int lost,
        int faultsFixed,
        string beaconDark)
    {
        StringBuilder sb = new StringBuilder();

        string title = failed
            ? Color(badColor, "SHIFT FAILED")
            : "SHIFT COMPLETE";

        sb.Append(Size(105, title)).Append('\n');

        string rating = failed
            ? Color(badColor, "TOO MANY BOATS LOST")
            : Color(goodColor, new string('*', stars)) + Color(faintColor, new string('*', 3 - stars));

        sb.Append(Size(failed ? 75 : 240, rating)).Append('\n');
        sb.Append(Size(100, Tally(boats))).Append('\n');
        sb.Append(Size(40, " ")).Append('\n');

        sb.Append(Size(80, $"GUIDED  {guided}      LOST  {lost}")).Append('\n');
        sb.Append(Size(80, $"FAULTS FIXED  {faultsFixed}")).Append('\n');
        sb.Append(Size(80, $"BEACON DARK  {beaconDark}")).Append('\n');
        sb.Append(Size(40, " ")).Append('\n');
        sb.Append(Size(70, Color(faintColor, "NEXT SHIFT: PANEL BUTTON")));

        SetContent(sb.ToString());
    }

    // =========================================================
    // FORMATTING
    // =========================================================

    private string Tally(IReadOnlyList<BoatResult> boats)
    {
        StringBuilder sb = new StringBuilder();

        for (int i = 0; i < boats.Count; i++)
        {
            if (i > 0)
                sb.Append("  ");

            switch (boats[i])
            {
                case BoatResult.Guided:
                    sb.Append(Color(goodColor, "O"));
                    break;

                case BoatResult.Lost:
                    sb.Append(Color(badColor, "X"));
                    break;

                default:
                    sb.Append(Color(faintColor, "_"));
                    break;
            }
        }

        return sb.ToString();
    }

    private static string Size(int percent, string content)
    {
        return $"<size={percent}%>{content}</size>";
    }

    private static string Color(Color color, string content)
    {
        return $"<color=#{ColorUtility.ToHtmlStringRGBA(color)}>{content}</color>";
    }

    private void SetContent(string content)
    {
        if (text == null || content == lastContent)
            return;

        lastContent = content;
        text.color = chalkColor;
        text.text = content;
    }
}
