using System.Text.Json.Nodes;
using CrestApps.OrchardCore.OfficeEvaluation.Running;
using CrestApps.OrchardCore.OfficeEvaluation.Tasks;

namespace CrestApps.OrchardCore.OfficeEvaluation.Tests;

public sealed class ApprovalScriptTests
{
    [Fact]
    public void Settle_GivesBackOnlyTheCallThatCameToNothing()
    {
        var script = new ApprovalScript([new TaskApproval("refundOrder"), new TaskApproval("sendEmail")]);

        Assert.True(script.Allows("1", "refundOrder", []));
        Assert.True(script.Allows("2", "sendEmail", []));

        script.Settle(callId => callId == "2");

        Assert.False(script.Allows("3", "refundOrder", []));
        Assert.True(script.Allows("4", "sendEmail", []));

        // What was settled once stays so.
        script.Settle(callId => callId != "4");

        Assert.False(script.Allows("5", "refundOrder", []));
        Assert.False(script.Allows("6", "sendEmail", []));
    }
}
