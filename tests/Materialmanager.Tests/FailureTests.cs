using Materialmanager.Data;
using Xunit;

namespace Materialmanager.Tests;

public class FailureTests
{
    private static AppData With(string result) => new() { Jobs = [new PrintJob { Id = "j", Result = result }] };

    [Fact]
    public void AReasonMakesAFinishedPrintAReject()
    {
        var d = With("finished");
        Failures.ReasonIn(d, "j", " adhesion\n ");
        Assert.Equal(("adhesion", "bad"), (d.Jobs[0].FailReason, d.Jobs[0].Rating));
        // Doch gut geworden: der Grund verschwindet mit
        Failures.RateIn(d, "j", "good");
        Assert.Equal((null, "good"), (d.Jobs[0].FailReason, d.Jobs[0].Rating));
        Assert.Throws<InvalidOperationException>(() => Failures.RateIn(d, "j", "super"));
    }

    [Fact]
    public void ACancelledPrintKeepsItsResult()
    {
        var d = With("cancelled");
        Failures.ReasonIn(d, "j", new string('x', 90));
        Assert.Equal((60, null, "cancelled"), (d.Jobs[0].FailReason!.Length, d.Jobs[0].Rating, d.Jobs[0].Result));
        Failures.ReasonIn(d, "j", "");
        Assert.Null(d.Jobs[0].FailReason);
        d = With("running");
        Failures.ReasonIn(d, "j", "clog");
        Assert.Null(d.Jobs[0].FailReason);
    }

    [Fact]
    public void OnlyNozzlesInThisPrinterCount()
    {
        var d = new AppData { Nozzles = [
            new Nozzle { Id = "a", State = "installed", PrinterId = "p" }, new Nozzle { Id = "b", State = "used", PrinterId = "p" },
            new Nozzle { Id = "c", State = "installed", PrinterId = "q" }] };
        Assert.Equal(["a"], Failures.NozzlesIn(d, "p"));
    }
}
