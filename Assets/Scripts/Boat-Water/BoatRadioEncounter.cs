
using System;
using UnityEngine;

// =============================================================
// ENUMS
// =============================================================

public enum BoatRadioVariationSelection
{
    Random,
    Sequential,
    RandomWithoutRepetition
}

public enum BoatRadioResponseAction
{
    KeepWaiting,
    AssignRoute,
    ResumeCurrentRoute
}

// =============================================================
// RESPONSE OPTION
// =============================================================

[Serializable]
public class BoatRadioResponseOption
{
    [Header("Displayed Text Variations")]
    [Tooltip("One phrase is randomly selected whenever this transmission is prepared.")]
    [SerializeField, TextArea(1, 3)]
    private string[] textVariants = new string[1];

    [Header("Gameplay Action")]
    [SerializeField]
    private BoatRadioResponseAction action =
        BoatRadioResponseAction.KeepWaiting;

    [Tooltip("Only used when Action is AssignRoute.")]
    [SerializeField]
    private BoatRoute routeToAssign;

    public BoatRadioResponseAction Action => action;

    public BoatRoute RouteToAssign => routeToAssign;

    public bool TryGetRandomText(
        out string selectedText,
        out string error)
    {
        selectedText = null;
        error = null;

        if (textVariants == null || textVariants.Length == 0)
        {
            error = "No text variations have been configured.";
            return false;
        }

        // Count only non-empty text entries.
        int validCount = 0;

        foreach (string text in textVariants)
        {
            if (!string.IsNullOrWhiteSpace(text))
                validCount++;
        }

        if (validCount == 0)
        {
            error = "All text variations are empty.";
            return false;
        }

        // Select a random valid entry.
        int selectedIndex = UnityEngine.Random.Range(
            0,
            validCount
        );

        for (int i = 0; i < textVariants.Length; i++)
        {
            if (string.IsNullOrWhiteSpace(textVariants[i]))
                continue;

            if (selectedIndex == 0)
            {
                selectedText = textVariants[i];
                break;
            }

            selectedIndex--;
        }

        // Validate the gameplay action.
        if (action == BoatRadioResponseAction.AssignRoute &&
            routeToAssign == null)
        {
            error =
                "Action is AssignRoute, but Route To Assign is missing.";

            selectedText = null;
            return false;
        }

        return true;
    }

    private void OnValidate()
    {
        if (textVariants == null)
            return;

        for (int i = 0; i < textVariants.Length; i++)
        {
            if (textVariants[i] == null)
                textVariants[i] = "";
        }
    }
}

// =============================================================
// TRANSMISSION VARIATION
// =============================================================

[Serializable]
public class BoatRadioTransmissionVariation
{
    [Header("Incoming Message")]
    [SerializeField, TextArea(3, 6)]
    private string incomingMessage;

    [SerializeField, Range(0, 6)]
    private int requiredFrequency = 3;

    [Header("Response Options")]
    [SerializeField]
    private BoatRadioResponseOption[] responseOptions =
        new BoatRadioResponseOption[0];

    public BoatRadioResponseOption[] ResponseOptions => responseOptions;

    public bool TryPrepare(
        out string message,
        out int frequency,
        out string[] responseTexts,
        out BoatRadioResponseOption[] responseActions,
        out string error)
    {
        message = null;
        frequency = requiredFrequency;
        responseTexts = Array.Empty<string>();
        responseActions = Array.Empty<BoatRadioResponseOption>();
        error = null;

        if (string.IsNullOrWhiteSpace(incomingMessage))
        {
            error = "Incoming message is empty.";
            return false;
        }

        if (responseOptions == null || responseOptions.Length == 0)
        {
            error = "No response options have been configured.";
            return false;
        }

        string[] preparedTexts =
            new string[responseOptions.Length];

        BoatRadioResponseOption[] preparedActions =
            new BoatRadioResponseOption[responseOptions.Length];

        for (int i = 0; i < responseOptions.Length; i++)
        {
            BoatRadioResponseOption response = responseOptions[i];

            if (response == null)
            {
                error = $"Response option {i} is missing.";
                return false;
            }

            if (!response.TryGetRandomText(
                out string selectedText,
                out string responseError))
            {
                error = $"Response option {i}: {responseError}";
                return false;
            }

            preparedTexts[i] = selectedText;
            preparedActions[i] = response;
        }

        message = incomingMessage;
        frequency = requiredFrequency;
        responseTexts = preparedTexts;
        responseActions = preparedActions;

        return true;
    }

    private void OnValidate()
    {
        requiredFrequency = Mathf.Clamp(
            requiredFrequency,
            0,
            6
        );
    }
}

// =============================================================
// BOAT RADIO ENCOUNTER
// =============================================================

[DisallowMultipleComponent]
public class BoatRadioEncounter : MonoBehaviour
{
    [Header("Transmission Selection")]
    [SerializeField]
    private BoatRadioVariationSelection selectionMode =
        BoatRadioVariationSelection.Random;

    [Header("Transmission Variations")]
    [Tooltip("Each entry is a possible incoming message with its own response options.")]
    [SerializeField]
    private BoatRadioTransmissionVariation[] variations =
        new BoatRadioTransmissionVariation[1];

    private int nextSequentialIndex;

    private int previousRandomIndex = -1;

    public int VariationCount =>
        variations != null ? variations.Length : 0;

    /// <summary>Every route any response of this encounter can assign.</summary>
    public System.Collections.Generic.IEnumerable<BoatRoute> GetAssignableRoutes()
    {
        if (variations == null)
            yield break;

        foreach (BoatRadioTransmissionVariation variation in variations)
        {
            if (variation == null || variation.ResponseOptions == null)
                continue;

            foreach (BoatRadioResponseOption option in variation.ResponseOptions)
            {
                if (option != null &&
                    option.Action == BoatRadioResponseAction.AssignRoute &&
                    option.RouteToAssign != null)
                {
                    yield return option.RouteToAssign;
                }
            }
        }
    }

    // =========================================================
    // TRANSMISSION PREPARATION
    // =========================================================

    public bool TryPrepareTransmission(
        out string message,
        out int requiredFrequency,
        out string[] responseTexts,
        out BoatRadioResponseOption[] responseActions,
        out string error)
    {
        message = null;
        requiredFrequency = 0;
        responseTexts = Array.Empty<string>();
        responseActions = Array.Empty<BoatRadioResponseOption>();
        error = null;

        if (variations == null || variations.Length == 0)
        {
            error = "No transmission variations are configured.";
            return false;
        }

        int selectedIndex = GetNextVariationIndex();

        BoatRadioTransmissionVariation selectedVariation =
            variations[selectedIndex];

        if (selectedVariation == null)
        {
            error = $"Transmission variation {selectedIndex} is missing.";
            return false;
        }

        // Prepare the selected message and its responses.
        // Random text alternatives are chosen only once here.
        if (!selectedVariation.TryPrepare(
            out message,
            out requiredFrequency,
            out responseTexts,
            out responseActions,
            out error))
        {
            error = $"Variation {selectedIndex}: {error}";
            return false;
        }

        // Only advance the selection after successful preparation.
        RegisterSelectedVariation(selectedIndex);

        return true;
    }

    // =========================================================
    // VARIATION SELECTION
    // =========================================================

    private int GetNextVariationIndex()
    {
        int count = variations.Length;

        switch (selectionMode)
        {
            case BoatRadioVariationSelection.Sequential:

                return nextSequentialIndex % count;

            case BoatRadioVariationSelection.RandomWithoutRepetition:

                if (count <= 1 || previousRandomIndex < 0)
                    return UnityEngine.Random.Range(0, count);

                int candidate =
                    UnityEngine.Random.Range(0, count - 1);

                if (candidate >= previousRandomIndex)
                    candidate++;

                return candidate;

            case BoatRadioVariationSelection.Random:
            default:

                return UnityEngine.Random.Range(0, count);
        }
    }

    private void RegisterSelectedVariation(int index)
    {
        switch (selectionMode)
        {
            case BoatRadioVariationSelection.Sequential:

                nextSequentialIndex = (index + 1) % variations.Length;
                break;

            case BoatRadioVariationSelection.RandomWithoutRepetition:

                previousRandomIndex = index;
                break;
        }
    }

    // =========================================================
    // INSPECTOR VALIDATION
    // =========================================================

    private void OnValidate()
    {
        if (variations == null)
            return;

        nextSequentialIndex = Mathf.Clamp(
            nextSequentialIndex,
            0,
            Mathf.Max(0, variations.Length - 1)
        );
    }
}
