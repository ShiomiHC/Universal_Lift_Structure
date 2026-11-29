namespace Universal_Lift_Structure;

internal sealed class ULS_PresentationFallback
{
    internal bool Missing { get; private set; }

    internal void MarkMissing()
    {
        Missing = true;
    }

    internal bool Suppresses(bool misdraws)
    {
        if (!Missing || !misdraws)
        {
            return false;
        }

        ProbeSuppressed++;
        return true;
    }

    internal void RecordSuppressed(int count)
    {
        ProbeSuppressed += count;
    }

    internal int ProbeSuppressed;

    internal void SetMissingForProbe(bool missing)
    {
        Missing = missing;
        ProbeSuppressed = 0;
    }
}
