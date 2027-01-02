namespace CrestApps.OrchardCore.OutboundRules.Reference;

/// <summary>
/// Says whether a contact is lawful, in the plainest way that can be written down: one question after the other, for every
/// place the person may be in.
/// </summary>
public static class LawReader
{
    private const int _oldestRegistryCopyDays = 31;
    private const int _oldestRequestDays = 30;

    /// <summary>
    /// Reads the laws for a contact.
    /// </summary>
    /// <param name="contact">The contact.</param>
    /// <returns>Whether it is lawful, and what is against it.</returns>
    public static LawAnswer Read(PlannedContact contact)
    {
        ArgumentNullException.ThrowIfNull(contact);

        var problems = new SortedSet<string>(StringComparer.Ordinal);

        AddStops(contact, problems);
        AddRequest(contact, problems);
        AddRegistry(contact, problems);

        foreach (var place in contact.Places)
        {
            AddConsent(contact, place.Code, problems);
            AddFrequency(contact, place.Code, problems);

            foreach (var zone in place.TimeZoneId is null ? LawTable.TimeZones[place.Code] : [place.TimeZoneId])
            {
                AddHours(contact, place.Code, TimeZoneInfo.ConvertTimeFromUtc(contact.AtUtc, TimeZoneInfo.FindSystemTimeZoneById(zone)), problems);
            }
        }

        return new LawAnswer([.. problems]);
    }

    private static bool IsInTheStates(string place)
        => place.StartsWith("US", StringComparison.Ordinal);

    private static bool IsSelling(PlannedContact contact)
        => contact.Reason == ContactReason.Selling;

    // A voice only matters in a call.
    private static bool HasMadeVoice(PlannedContact contact)
        => !contact.IsText && (contact.Way == ContactWay.Unknown || contact.Way.HasFlag(ContactWay.WithAMadeVoice));

    private static bool IsFromAList(PlannedContact contact)
        => contact.Way == ContactWay.Unknown || contact.Way.HasFlag(ContactWay.FromAList);

    private static bool IsByMachine(PlannedContact contact)
        => contact.Way != ContactWay.ByHand;

    private static void AddStops(PlannedContact contact, SortedSet<string> problems)
    {
        // A code somebody waits for is not a call they asked to stop.
        if (contact.Reason == ContactReason.SendingACode)
        {
            return;
        }

        if (contact.IsText ? contact.SaidStopToTexts : contact.SaidStopToCalls)
        {
            problems.Add("stop");
        }

        // In the United States a stop to a machine reaches both its calls and its texts.
        if (IsSelling(contact) &&
            IsByMachine(contact) &&
            (contact.SaidStopToCalls || contact.SaidStopToTexts) &&
            contact.Places.Any(place => IsInTheStates(place.Code)))
        {
            problems.Add("stop");
        }
    }

    private static void AddRequest(PlannedContact contact, SortedSet<string> problems)
    {
        if (contact.Reason == ContactReason.AskedToCallBack &&
            (contact.AskedToCallBackUtc is not { } asked || contact.AtUtc - asked > TimeSpan.FromDays(_oldestRequestDays)))
        {
            problems.Add("no-request");
        }
    }

    private static void AddRegistry(PlannedContact contact, SortedSet<string> problems)
    {
        // The Canadian registry is about calls.
        var isOfTheStates = IsInTheStates(contact.Places[0].Code);

        if (!IsSelling(contact) || (contact.IsText && !isOfTheStates))
        {
            return;
        }

        var isWaived = isOfTheStates
            ? Agreed(contact, AgreementStrength.Signed) || Dealt(contact, "purchase", 18) || Dealt(contact, "inquiry", 3)
            : Agreed(contact, AgreementStrength.Said) || Dealt(contact, "purchase", 18) || Dealt(contact, "inquiry", 6);

        if (isWaived)
        {
            return;
        }

        // Who calls by hand without a registry is told so, and looks it up or doesn't. A machine can't.
        var isFine = contact.Registry switch
        {
            RegistryKnowledge.NotThere => contact.RegistryAgeDays <= _oldestRegistryCopyDays,
            RegistryKnowledge.NeverAsked => !IsByMachine(contact),
            _ => false,
        };

        if (!isFine)
        {
            problems.Add("registry");
        }
    }

    private static void AddConsent(PlannedContact contact, string place, SortedSet<string> problems)
    {
        var isOfTheStates = IsInTheStates(place);

        if (isOfTheStates && IsByMachine(contact) && contact.HasNewOwner &&
            contact.Reason is ContactReason.Selling or ContactReason.Telling or ContactReason.AboutADeal)
        {
            problems.Add("new-owner");
        }

        if (!isOfTheStates)
        {
            // Canada's law on electronic messages, and its rules on devices that call and speak.
            if (IsSelling(contact) && contact.IsText &&
                !Agreed(contact, AgreementStrength.Said) && !Dealt(contact, "purchase", 24) && !Dealt(contact, "inquiry", 6))
            {
                problems.Add("consent");
            }

            if (IsSelling(contact) && HasMadeVoice(contact) && !Agreed(contact, AgreementStrength.Said, namesWay: true))
            {
                problems.Add("consent");
            }

            return;
        }

        if (IsSelling(contact))
        {
            var needsSignature = contact.IsText
                ? IsByMachine(contact)
                : HasMadeVoice(contact) || (IsFromAList(contact) && LawTable.NeedsSignatureForLists(place));

            if (needsSignature && !Agreed(contact, AgreementStrength.Signed, namesWay: HasMadeVoice(contact)))
            {
                problems.Add("consent");
            }
        }
        else if (HasMadeVoice(contact) &&
            contact.Reason is ContactReason.Telling or ContactReason.AboutADeal &&
            !Agreed(contact, AgreementStrength.Said))
        {
            problems.Add("consent");
        }
    }

    private static void AddFrequency(PlannedContact contact, string place, SortedSet<string> problems)
    {
        if (!IsSelling(contact) || LawTable.GetLargestNumber(place, HasMadeVoice(contact)) is not var (times, hours, sameSubject, withTexts))
        {
            return;
        }

        var counted = contact.Earlier.Count(earlier =>
            earlier.AtUtc > contact.AtUtc.AddHours(-hours) &&
            (withTexts || !earlier.IsText) &&
            (!sameSubject || earlier.Subject is null || contact.Subject is null || earlier.Subject == contact.Subject));

        if (counted >= times)
        {
            problems.Add("too-often");
        }
    }

    private static void AddHours(PlannedContact contact, string place, DateTime local, SortedSet<string> problems)
    {
        if (IsSelling(contact) && LawTable.GetSellingHours(place, DateOnly.FromDateTime(local), contact.IsText).Any(hours => !hours.Allow(local)))
        {
            problems.Add("hours");
        }

        if (!contact.IsText &&
            LawTable.GetMachineHours(place, contact.Reason, HasMadeVoice(contact), IsFromAList(contact)) is { } machineHours &&
            !machineHours.Allow(local))
        {
            problems.Add("hours");
        }
    }

    private static bool Agreed(PlannedContact contact, AgreementStrength strength, bool namesWay = false)
        => contact.Agreements.Any(agreement =>
            Counts(contact, agreement) &&
            agreement.Strength >= strength &&
            (!namesWay || ((agreement.NamesMadeVoice || !HasMadeVoice(contact)) && (agreement.NamesAutodialer || !IsFromAList(contact)))));

    private static bool Dealt(PlannedContact contact, string deal, int months)
        => contact.Agreements.Any(agreement =>
            Counts(contact, agreement) &&
            agreement.Strength == AgreementStrength.Implied &&
            agreement.Deal == deal &&
            contact.AtUtc < agreement.GivenUtc.AddMonths(months));

    private static bool Counts(PlannedContact contact, Agreement agreement)
        => agreement.ForTexts == contact.IsText &&
            (agreement.For == contact.Reason || (agreement.For == ContactReason.Selling && contact.Reason == ContactReason.Telling)) &&
            !(agreement.TakenBackUtc <= contact.AtUtc);
}
