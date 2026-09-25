using Xunit;

namespace LibreKO.Tests;

public class DiagTests
{
    [Fact]
    public void SlowLogTextIsNotBuiltWhileLoggingIsOff()
    {
        bool was = Diag.SlowLog;
        try
        {
            int built = 0;
            Diag.SlowLog = false;
            Diag.Slow($"entity {++built}", null);
            Assert.Equal(0, built);

            Diag.SlowLog = true;
            Diag.Slow($"entity {++built}", null);
            Assert.Equal(1, built);
        }
        finally
        {
            Diag.SlowLog = was;
        }
    }
}
