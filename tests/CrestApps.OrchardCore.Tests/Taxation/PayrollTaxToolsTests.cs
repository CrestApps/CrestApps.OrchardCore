using System.ComponentModel;
using System.Diagnostics;

namespace CrestApps.OrchardCore.Tests.Taxation;

/// <summary>
/// The scripts that make the shipped tax rules from the recorded facts: the recipes and the register of documents are what
/// they write, and their own tests pass.
/// </summary>
public sealed class PayrollTaxToolsTests
{
    [Theory]
    [InlineData("utilities/payroll-tax/build_state_recipes.py", "--check")]
    [InlineData("utilities/payroll-tax/build_source_register.py", "--check")]
    [InlineData("utilities/payroll-tax/build_coverage_page.py", "--check")]
    [InlineData("utilities/payroll-tax/build_local_tax_places.py", "--check")]
    [InlineData("utilities/payroll-tax/build_wage_files.py", "--check")]
    [InlineData("utilities/payroll-tax/build_state_returns.py", "--check")]
    [InlineData("-m", "unittest", "discover", "-s", "utilities/payroll-tax/tests")]
    public async Task TheTool_FindsNothingToChange(params string[] arguments)
    {
        var start = new ProcessStartInfo("python3", arguments)
        {
            WorkingDirectory = ShippedTaxRules.Root(),
            RedirectStandardError = true,
            RedirectStandardOutput = true,
        };

        using var process = new Process { StartInfo = start };

        try
        {
            process.Start();
        }
        catch (Win32Exception)
        {
            Assert.Skip("Python 3 isn't installed.");
        }

        var output = process.StandardOutput.ReadToEndAsync(TestContext.Current.CancellationToken);
        var errors = process.StandardError.ReadToEndAsync(TestContext.Current.CancellationToken);

        await process.WaitForExitAsync(TestContext.Current.CancellationToken);

        Assert.True(process.ExitCode == 0, await output + await errors);
    }
}
