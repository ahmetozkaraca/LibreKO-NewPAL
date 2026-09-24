namespace LibreKO;

public static class FxNearest
{
    public static int Select(System.ReadOnlySpan<float> distanceSq, int limit, float maxDistanceSq,
        System.Span<bool> chosen)
    {
        chosen.Clear();
        for (int i = 0; i < distanceSq.Length; i++)
            if (distanceSq[i] < 0f) chosen[i] = true;
        int picked = 0;
        while (picked < limit)
        {
            int best = -1;
            float bestDistance = maxDistanceSq;
            for (int i = 0; i < distanceSq.Length; i++)
            {
                if (chosen[i] || float.IsPositiveInfinity(distanceSq[i]) || distanceSq[i] > bestDistance) continue;
                best = i;
                bestDistance = distanceSq[i];
            }
            if (best < 0) break;
            chosen[best] = true;
            picked++;
        }
        return picked;
    }
}
