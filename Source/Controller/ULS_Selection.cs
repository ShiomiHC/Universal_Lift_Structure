namespace Universal_Lift_Structure;

internal static class ULS_Selection
{
    internal static IReadOnlyList<Building_LiftController> SelectedControllers()
    {
        List<Building_LiftController> controllers = new();
        List<object> selectedObjects = Find.Selector?.SelectedObjectsListForReading;
        if (selectedObjects != null)
        {
            for (int i = 0; i < selectedObjects.Count; i++)
            {
                if (selectedObjects[i] is Building_LiftController controller)
                {
                    controllers.Add(controller);
                }
            }
        }

        controllers.Sort((a, b) => a.thingIDNumber.CompareTo(b.thingIDNumber));
        return controllers;
    }

    internal static Building_LiftController FirstSelectedController()
    {
        List<object> selectedObjects = Find.Selector?.SelectedObjectsListForReading;
        if (selectedObjects != null)
        {
            for (int i = 0; i < selectedObjects.Count; i++)
            {
                if (selectedObjects[i] is Building_LiftController controller)
                {
                    return controller;
                }
            }
        }

        return null;
    }

    internal static IReadOnlyList<Comp_ULS_LiftDrive> SelectedDrives()
    {
        List<Comp_ULS_LiftDrive> drives = new();
        List<object> selectedObjects = Find.Selector?.SelectedObjectsListForReading;
        if (selectedObjects != null)
        {
            for (int i = 0; i < selectedObjects.Count; i++)
            {
                if (selectedObjects[i] is Thing thing && thing.Faction == Faction.OfPlayer &&
                    thing.TryGetComp<Comp_ULS_LiftDrive>() is { } drive)
                {
                    drives.Add(drive);
                }
            }
        }

        drives.Sort((a, b) => a.parent.thingIDNumber.CompareTo(b.parent.thingIDNumber));
        return drives;
    }
}
