using IsoRim;
using Verse;

namespace Universal_Lift_Structure.Compat.WithIsoRimWaylith;

public class SectionLayer_ULS_IsoRimLoweredGhosts : SectionLayer_ULS_LoweredGhosts
{
    public SectionLayer_ULS_IsoRimLoweredGhosts(Section section)
        : base(section)
    {
    }

    internal override bool ViewMatches() => !ULS_LiftPresenter.IsDefaultView(Map);

    internal override ULS_LiftPresenter PrintPresenter => ULS_IsoRimLiftPresenter.Instance;

    internal override int PrintStateKey => Gen.HashCombineInt(View3D.Stamp, IsoRimMod.Settings.doors3D ? 1 : 2);
}
