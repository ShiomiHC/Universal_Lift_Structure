namespace Universal_Lift_Structure;

internal static class ULS_DeconstructNoticeBatch
{
    private static int frame = -1;

    [ULS_ScratchBuffer]
    internal static readonly HashSet<Building_LiftController> LinkedControllers = new();

    private static readonly HashSet<int> ClickedIds = new();

    [ULS_ScratchBuffer]
    internal static readonly List<Building_ULS_ControllerRuin> Ruins = new();

    [ULS_ScratchBuffer]
    internal static readonly List<string> RuinReasons = new();

    private static readonly HashSet<int> StowedRangeIds = new();
    [ULS_ScratchBuffer]
    private static readonly Dictionary<Building_LiftController, List<string>> StowedRefunds = new();

    internal static void AddStowedRefund(ULS_LinkedRange range)
    {
        Begin();
        if (range.controllers.Any(c => StowedRangeIds.Contains(c.thingIDNumber))) return;
        List<string> names = new();
        foreach (var record in range.records)
        {
            if (record.stowedTray >= 0 && record.thing is Building building && !building.def.Minifiable)
                names.Add(building.LabelCap);
        }
        if (names.Count == 0) return;
        foreach (var controller in range.controllers) StowedRangeIds.Add(controller.thingIDNumber);
        StowedRefunds.Add(range.controllers[0], names);
    }

    private static void Begin()
    {
        int currentFrame = RealTime.frameCount;
        if (currentFrame == frame)
        {
            return;
        }

        Reset();
        frame = currentFrame;
    }

    internal static void AddLinked(List<Building_LiftController> controllers, Building_LiftController clicked)
    {
        Begin();
        for (int i = 0; i < controllers.Count; i++)
        {
            if (ClickedIds.Contains(controllers[i].thingIDNumber))
            {
                return;
            }
        }

        ClickedIds.Add(clicked.thingIDNumber);
        for (int i = 0; i < controllers.Count; i++)
        {
            LinkedControllers.Add(controllers[i]);
        }
    }

    internal static void AddRuin(Building_ULS_ControllerRuin ruin, TaggedString reason)
    {
        Begin();
        if (!Ruins.Contains(ruin))
        {
            Ruins.Add(ruin);
            RuinReasons.Add(reason.ToString());
        }
    }

    internal static void Flush()
    {
        if (frame != RealTime.frameCount)
        {
            Reset();
            return;
        }

        List<Thing> linkedTargets = new List<Thing>();
        foreach (Building_LiftController controller in LinkedControllers)
        {
            if (controller.Spawned && !ClickedIds.Contains(controller.thingIDNumber))
            {
                linkedTargets.Add(controller);
            }
        }

        if (linkedTargets.Count > 0)
        {
            Messages.Message("ULS_Message_LinkedRange_Deconstruct".Translate(linkedTargets.Count),
                new LookTargets(linkedTargets), MessageTypeDefOf.CautionInput, historical: false);
        }

        if (StowedRefunds.Count > 0)
        {
            List<Thing> targets = StowedRefunds.Keys.Where(c => c.Spawned).Cast<Thing>().ToList();
            if (targets.Count > 0)
            {
                string names = StowedRefunds.Where(pair => pair.Key.Spawned)
                    .SelectMany(pair => pair.Value).Distinct().ToCommaList();
                Messages.Message("ULS_Message_Tray_StowedDeconstruct".Translate(names), new LookTargets(targets),
                    MessageTypeDefOf.CautionInput, historical: false);
            }
        }

        List<string> reasons = new List<string>();
        List<List<Thing>> targetsByReason = new List<List<Thing>>();
        for (int i = 0; i < Ruins.Count; i++)
        {
            if (!Ruins[i].Spawned)
            {
                continue;
            }

            int index = reasons.IndexOf(RuinReasons[i]);
            if (index < 0)
            {
                index = reasons.Count;
                reasons.Add(RuinReasons[i]);
                targetsByReason.Add(new List<Thing>());
            }

            targetsByReason[index].Add(Ruins[i]);
        }

        for (int i = 0; i < reasons.Count; i++)
        {
            Messages.Message("ULS_Message_Ruin_ForceClear".Translate(reasons[i]),
                new LookTargets(targetsByReason[i]), MessageTypeDefOf.CautionInput, historical: false);
        }

        ClearPending();
    }

    private static void ClearPending()
    {
        LinkedControllers.Clear();
        StowedRefunds.Clear();
        Ruins.Clear();
        RuinReasons.Clear();
    }

    private static void Reset()
    {
        ClearPending();
        ClickedIds.Clear();
        StowedRangeIds.Clear();
        frame = -1;
    }

    internal static void ClearStaticCaches()
    {
        ClearPending();
        ClickedIds.Clear();
        StowedRangeIds.Clear();
        frame = -1;
    }

    internal static bool IsEmpty => ClickedIds.Count == 0 && StowedRangeIds.Count == 0;
}
