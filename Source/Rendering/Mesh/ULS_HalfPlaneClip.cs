namespace Universal_Lift_Structure;

internal interface IULS_ClipVertex<TSelf> where TSelf : struct, IULS_ClipVertex<TSelf>
{
    float Along(bool alongX);

    static abstract TSelf Lerp(in TSelf from, in TSelf to, float t);
}

internal static class ULS_HalfPlaneClip
{
    internal static void Clip<T>(ReadOnlySpan<T> source, List<T> target, float boundary, bool alongX,
        bool keepGreater, List<T> opposite = null) where T : struct, IULS_ClipVertex<T>
    {
        target.Clear();
        opposite?.Clear();
        if (keepGreater ? float.IsNegativeInfinity(boundary) : float.IsPositiveInfinity(boundary))
        {
            foreach (T vertex in source)
            {
                target.Add(vertex);
            }

            return;
        }

        int count = source.Length;
        if (count == 0)
        {
            return;
        }

        T previous = source[count - 1];
        float previousCoord = previous.Along(alongX);
        bool previousInside = keepGreater ? previousCoord >= boundary : previousCoord <= boundary;
        for (int i = 0; i < count; i++)
        {
            T current = source[i];
            float currentCoord = current.Along(alongX);
            bool currentInside = keepGreater ? currentCoord >= boundary : currentCoord <= boundary;
            if (currentInside != previousInside)
            {
                float span = currentCoord - previousCoord;
                float t = Math.Abs(span) < 1e-9f ? 0f : (boundary - previousCoord) / span;
                T cut = T.Lerp(previous, current, Math.Clamp(t, 0f, 1f));
                target.Add(cut);
                opposite?.Add(cut);
            }

            if (currentInside)
            {
                target.Add(current);
            }
            else
            {
                opposite?.Add(current);
            }

            previous = current;
            previousCoord = currentCoord;
            previousInside = currentInside;
        }
    }

    internal static void Clip<T>(List<T> source, List<T> target, float boundary, bool alongX, bool keepGreater)
        where T : struct, IULS_ClipVertex<T>
    {
        Clip(System.Runtime.InteropServices.CollectionsMarshal.AsSpan(source), target, boundary, alongX,
            keepGreater);
    }

    internal static void AppendFanTriangles(List<int> triangles, int start, int vertexCount)
    {
        for (int i = 1; i < vertexCount - 1; i++)
        {
            triangles.Add(start);
            triangles.Add(start + i);
            triangles.Add(start + i + 1);
        }
    }
}
