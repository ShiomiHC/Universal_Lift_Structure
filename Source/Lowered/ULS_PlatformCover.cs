namespace Universal_Lift_Structure;

internal static class ULS_PlatformCover
{
    private const float CellCheckPerTick = 0.0006f;
    private const float SnowMeltRateFactor = 0.0058f;
    private const float SandDissipatePerCheck = 1f / 180f;

    private const float ShaftTemperature = 15f;

    internal static void Close(Building_LiftController controller)
    {
        if (controller.CoverSealed)
        {
            return;
        }

        Map map = controller.Map;
        IntVec3 cell = controller.Position;
        bool sand = ModsConfig.OdysseyActive;
        float plateSnow = PlateSnow(controller);
        float plateSand = PlateSand(controller);
        controller.ClearPlateCover();
        controller.RecordCarriedCover(map.snowGrid.GetDepth(cell), sand ? map.sandGrid.GetDepth(cell) : 0f,
            Find.TickManager.TicksGame);
        map.snowGrid.SetDepth(cell, plateSnow);
        if (sand)
        {
            map.sandGrid.SetDepth(cell, plateSand);
        }
    }

    internal static void SealWithoutCarry(Building_LiftController controller)
    {
        if (!controller.CoverSealed)
        {
            controller.RecordCarriedCover(0f, 0f, Find.TickManager.TicksGame);
        }
    }

    internal static void Open(Building_LiftController controller)
    {
        if (!controller.CoverSealed)
        {
            return;
        }

        Map map = controller.Map;
        IntVec3 cell = controller.Position;
        bool sandPresent = ModsConfig.OdysseyActive;
        float snow = CarriedSnow(controller);
        float sand = CarriedSand(controller);
        controller.TakeCarriedCover();
        controller.RecordPlateCover(map.snowGrid.GetDepth(cell), sandPresent ? map.sandGrid.GetDepth(cell) : 0f,
            Find.TickManager.TicksGame);
        map.snowGrid.SetDepth(cell, snow);
        if (sandPresent)
        {
            map.sandGrid.SetDepth(cell, sand);
        }
    }

    internal static float PlateSnowOf(Building_LiftController controller)
    {
        return controller.CoverSealed ? controller.Map.snowGrid.GetDepth(controller.Position) : PlateSnow(controller);
    }

    internal static float PlateSandOf(Building_LiftController controller)
    {
        return controller.CoverSealed ? controller.Position.GetSandDepth(controller.Map) : PlateSand(controller);
    }

    private static float PlateSnow(Building_LiftController controller)
    {
        (float snow, _, int openedTick) = controller.PlateCover;
        return Math.Max(0f, snow - MeltAmountAt(ShaftTemperature) * ChecksSince(openedTick));
    }

    private static float PlateSand(Building_LiftController controller)
    {
        (_, float sand, int openedTick) = controller.PlateCover;
        return Math.Max(0f, sand - SandDissipatePerCheck * ChecksSince(openedTick));
    }

    internal static float PlatformSnowAt(Map map, IntVec3 cell)
    {
        return ULS_Utility.TryGetControllerAt(map, cell, out Building_LiftController controller) &&
               controller.CoverSealed
            ? CarriedSnow(controller)
            : map.snowGrid.GetDepth(cell);
    }

    internal static float PlatformSandAt(Map map, IntVec3 cell)
    {
        return ULS_Utility.TryGetControllerAt(map, cell, out Building_LiftController controller) &&
               controller.CoverSealed
            ? CarriedSand(controller)
            : cell.GetSandDepth(map);
    }

    internal static float CarriedSnow(Building_LiftController controller)
    {
        (float snow, _, int closedTick) = controller.CarriedCover;
        return Math.Max(0f, snow - MeltAmountAt(ShaftTemperature) * ChecksSince(closedTick));
    }

    internal static float CarriedSand(Building_LiftController controller)
    {
        (_, float sand, int closedTick) = controller.CarriedCover;
        return Math.Max(0f, sand - SandDissipatePerCheck * ChecksSince(closedTick));
    }

    private static float ChecksSince(int sinceTick)
    {
        return Math.Max(0, Find.TickManager.TicksGame - sinceTick) * CellCheckPerTick;
    }

    private static float MeltAmountAt(float temperature)
    {
        if (temperature < 0f)
        {
            return 0f;
        }

        return temperature < 10f
            ? temperature * temperature * SnowMeltRateFactor * 0.1f
            : temperature * SnowMeltRateFactor;
    }
}
