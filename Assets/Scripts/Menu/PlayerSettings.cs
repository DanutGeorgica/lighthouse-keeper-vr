using UnityEngine;

/// <summary>
/// The few things remembered between play sessions (PlayerPrefs).
/// </summary>
public static class PlayerSettings
{
    private const string TutorialDoneKey = "TutorialDone";
    private const string ShiftsKey = "Record.Shifts";
    private const string GuidedKey = "Record.Guided";
    private const string LostKey = "Record.Lost";
    private const string BestStarsKey = "Record.BestStars";

    public static bool TutorialDone
    {
        get => PlayerPrefs.GetInt(TutorialDoneKey, 0) == 1;
        set
        {
            PlayerPrefs.SetInt(TutorialDoneKey, value ? 1 : 0);
            PlayerPrefs.Save();
        }
    }

    /// <summary>Totals over every finished shift (BestStars is -1 when there is none).</summary>
    public static ShiftBoard.Record LoadRecord()
    {
        return new ShiftBoard.Record
        {
            ShiftsPlayed = PlayerPrefs.GetInt(ShiftsKey, 0),
            Guided = PlayerPrefs.GetInt(GuidedKey, 0),
            Lost = PlayerPrefs.GetInt(LostKey, 0),
            BestStars = PlayerPrefs.GetInt(BestStarsKey, -1)
        };
    }

    public static void SaveRecord(ShiftBoard.Record record)
    {
        PlayerPrefs.SetInt(ShiftsKey, record.ShiftsPlayed);
        PlayerPrefs.SetInt(GuidedKey, record.Guided);
        PlayerPrefs.SetInt(LostKey, record.Lost);
        PlayerPrefs.SetInt(BestStarsKey, record.BestStars);
        PlayerPrefs.Save();
    }
}
