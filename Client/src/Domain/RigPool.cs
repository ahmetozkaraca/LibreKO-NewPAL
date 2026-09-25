using System;
using System.Collections.Generic;

namespace LibreKO.Domain;

public static class RigPool
{
    public static void Collect<T>(T root, Func<T, int> count, Func<T, int, T> child, ICollection<T> into)
    {
        int n = count(root);
        for (int i = 0; i < n; i++)
        {
            var c = child(root, i);
            into.Add(c);
            Collect(c, count, child, into);
        }
    }

    public static void Strays<T>(T root, ISet<T> originals, Func<T, int> count, Func<T, int, T> child, List<T> into)
    {
        int n = count(root);
        for (int i = 0; i < n; i++)
        {
            var c = child(root, i);
            if (originals.Contains(c)) Strays(c, originals, count, child, into);
            else into.Add(c);
        }
    }
}
