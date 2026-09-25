namespace LibreKO;

public static class FxNearest
{
    [System.ThreadStatic] private static float[]? _keys;
    [System.ThreadStatic] private static int[]? _order;

    public static int Select(System.ReadOnlySpan<float> distanceSq, int limit, float maxDistanceSq,
        System.Span<bool> chosen)
    {
        chosen.Clear();
        if (_keys == null || _order == null || _keys.Length < distanceSq.Length)
        {
            _keys = new float[System.Math.Max(1, distanceSq.Length * 2)];
            _order = new int[_keys.Length];
        }
        int candidates = 0;
        for (int i = 0; i < distanceSq.Length; i++)
        {
            float d = distanceSq[i];
            if (d < 0f)
            {
                chosen[i] = true;
                continue;
            }
            if (float.IsPositiveInfinity(d) || d > maxDistanceSq) continue;
            _keys[candidates] = d;
            _order[candidates++] = i;
        }
        int picked = System.Math.Min(limit, candidates);
        if (picked < candidates) System.Array.Sort(_keys, _order, 0, candidates);
        for (int k = 0; k < picked; k++) chosen[_order[k]] = true;
        return picked;
    }
}
