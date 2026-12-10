namespace Universal_Lift_Structure;

internal sealed class ULS_PresentationFallback
{
    private readonly object gate = new object();
    private readonly HashSet<string> missingSites = new HashSet<string>();
    private volatile bool missing;

    internal bool Missing => missing;

    internal void Record(string site, bool injected)
    {
        lock (gate)
        {
            if (injected)
            {
                missingSites.Remove(site);
            }
            else
            {
                missingSites.Add(site);
            }

            missing = missingSites.Count > 0;
        }
    }
}
