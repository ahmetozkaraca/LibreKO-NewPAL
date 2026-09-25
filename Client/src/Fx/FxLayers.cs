using Godot;

namespace LibreKO;

public static class FxLayers
{
    public static T[] Repeat<T>(T[] source, int layers)
    {
        var result = new T[source.Length * layers];
        for (int layer = 0; layer < layers; layer++) System.Array.Copy(source, 0, result, layer * source.Length, source.Length);
        return result;
    }

    public static Vector2[] LayerIds(int vertices, int layers)
    {
        var ids = new Vector2[vertices * layers];
        for (int layer = 0; layer < layers; layer++)
            for (int v = 0; v < vertices; v++) ids[layer * vertices + v] = new Vector2(layer, 0f);
        return ids;
    }

    public static int[] Indices(int[] source, int vertices, int layers)
    {
        var result = new int[source.Length * layers];
        for (int layer = 0; layer < layers; layer++)
            for (int i = 0; i < source.Length; i++) result[layer * source.Length + i] = source[i] + layer * vertices;
        return result;
    }

    public static int[] Sequence(int count)
    {
        var result = new int[count];
        for (int i = 0; i < count; i++) result[i] = i;
        return result;
    }
}
