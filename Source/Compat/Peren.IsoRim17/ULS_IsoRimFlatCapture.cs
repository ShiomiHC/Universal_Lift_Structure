using IsoRim;

namespace Universal_Lift_Structure.Compat.WithIsoRimWaylith;

internal static class ULS_IsoRimFlatCapture
{
    private static bool view;
    private static bool active;
    private static bool billboard;
    private static bool skip;
    private static bool floor;
    private static bool floors;

    internal static void Begin()
    {
        view = View3D.Active;
        active = DrawHook.active;
        billboard = DrawHook.billboard;
        skip = DrawHook.skip;
        floor = DrawHook.floor;
        floors = Floors.On;
        View3D.Active = false;
        DrawHook.active = false;
        DrawHook.billboard = false;
        DrawHook.skip = false;
        DrawHook.floor = false;
        Floors.On = false;
    }

    internal static void End()
    {
        View3D.Active = view;
        DrawHook.active = active;
        DrawHook.billboard = billboard;
        DrawHook.skip = skip;
        DrawHook.floor = floor;
        Floors.On = floors;
    }
}
