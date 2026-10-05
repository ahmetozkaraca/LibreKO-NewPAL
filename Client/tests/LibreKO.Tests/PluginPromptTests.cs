using LibreKO.Plugins;
using Xunit;

namespace LibreKO.Tests;

public class PluginPromptTests
{
    private sealed class Host
    {
        public readonly List<DialogRequest> Shown = new();
        public readonly PluginPrompt Prompt;
        public int Closed;
        public int Changed;
        public int Confirmed;
        public int Cancelled;

        public Host()
        {
            Prompt = new PluginPrompt(request =>
            {
                Shown.Add(request);
                return () => Closed++;
            });
            Prompt.Changed += () => Changed++;
        }

        public void Ask(string message = "Ally invites you to a party.") =>
            Prompt.Show("Party Invite", message, "Join", "Decline", () => Confirmed++, () => Cancelled++);
    }

    [Fact]
    public void ARequestCarriesTheNativeTexts()
    {
        var host = new Host();
        host.Ask();

        var request = Assert.Single(host.Shown);
        Assert.Equal("Party Invite", request.Title);
        Assert.Equal("Ally invites you to a party.", request.Message);
        Assert.Equal("Join", request.ConfirmText);
        Assert.Equal("Decline", request.CancelText);
        Assert.True(request.Dismissable);
        Assert.Equal(1, host.Changed);
    }

    [Fact]
    public void AnAnswerClosesThePromptAndFiresOnce()
    {
        var host = new Host();
        host.Ask();
        var request = host.Shown[0];

        request.Confirm();
        request.Confirm();
        request.Cancel();

        Assert.Equal((1, 0, 1), (host.Confirmed, host.Cancelled, host.Closed));
        Assert.Equal(2, host.Changed);
    }

    [Fact]
    public void DismissingAnswersNo()
    {
        var host = new Host();
        host.Ask();

        host.Shown[0].Dismiss();

        Assert.Equal((0, 1, 1), (host.Confirmed, host.Cancelled, host.Closed));
    }

    [Fact]
    public void HidingClosesWithoutAnAnswer()
    {
        var host = new Host();
        host.Ask();

        host.Prompt.Hide();
        host.Prompt.Hide();
        host.Shown[0].Confirm();

        Assert.Equal((0, 0, 1), (host.Confirmed, host.Cancelled, host.Closed));
        Assert.Equal(2, host.Changed);
    }

    [Fact]
    public void ANewPromptReplacesTheOldOne()
    {
        var host = new Host();
        host.Ask("Waiting for Ally to accept the trade.");
        host.Ask("Opening the trade with Ally.");

        Assert.Equal(2, host.Shown.Count);
        Assert.Equal(1, host.Closed);
        host.Shown[0].Confirm();
        Assert.Equal(0, host.Confirmed);
        host.Shown[1].Confirm();
        Assert.Equal(1, host.Confirmed);
    }

    [Fact]
    public void APromptWithoutCancelStillAnswersADismiss()
    {
        var host = new Host();
        int cancels = 0;
        host.Prompt.Show("Trade request", "Waiting for Ally to accept the trade.", "Cancel", null,
            () => cancels++, () => cancels++);

        Assert.False(host.Shown[0].HasCancel);
        host.Shown[0].Dismiss();
        Assert.Equal(1, cancels);
    }
}
