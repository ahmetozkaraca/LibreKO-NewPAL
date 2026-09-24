using Godot;
using Xunit;

namespace LibreKO.Tests;

public class DiscBatchTests
{
    [Fact]
    public void EveryDiscIsAClosedFanOfItsOwnColour()
    {
        var batch = new DiscBatch();
        var centres = new[] { new Vector2(10, 10), new Vector2(50, 20), new Vector2(0, 0) };
        var colours = new[] { Colors.Red, Colors.Black, Colors.White };
        for (int i = 0; i < centres.Length; i++) batch.Add(centres[i], 3f + i, colours[i]);

        Assert.Equal(3, batch.Discs);
        Assert.Equal(3 * DiscBatch.Segments, batch.Triangles);
        for (int disc = 0; disc < centres.Length; disc++)
        {
            for (int t = 0; t < DiscBatch.Segments; t++)
            {
                int first = (disc * DiscBatch.Segments + t) * 3;
                var hub = batch.Indices[first];
                Assert.Equal(centres[disc], batch.Points[hub]);
                for (int corner = 0; corner < 3; corner++)
                    Assert.Equal(colours[disc], batch.Colors[batch.Indices[first + corner]]);
                Assert.Equal(3f + disc, batch.Points[batch.Indices[first + 1]].DistanceTo(centres[disc]), 3);
            }
        }
    }

    [Fact]
    public void DrawArraysAreExactlyTheSizeInUseAfterShrinking()
    {
        var batch = new DiscBatch();
        for (int i = 0; i < 10; i++) batch.Add(Vector2.Zero, 1f, Colors.Red);
        _ = batch.Indices;

        batch.Clear();
        batch.Add(Vector2.One, 2f, Colors.Blue);

        Assert.Equal(1, batch.Discs);
        Assert.Equal(batch.Triangles * 3, batch.Indices.Length);
        Assert.Equal(DiscBatch.Segments + 1, batch.Points.Length);
        Assert.Equal(batch.Points.Length, batch.Colors.Length);
        Assert.Equal(Vector2.One, batch.Points[0]);
    }

    [Fact]
    public void AnUnchangedBatchReusesItsDrawArrays()
    {
        var batch = new DiscBatch();
        batch.Add(Vector2.Zero, 1f, Colors.Red);
        var indices = batch.Indices;

        batch.Clear();
        batch.Add(Vector2.One, 1f, Colors.Red);

        Assert.Same(indices, batch.Indices);
    }
}
