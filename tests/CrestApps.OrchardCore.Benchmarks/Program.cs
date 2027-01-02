using System.Globalization;
using BenchmarkDotNet.Running;
using CrestApps.OrchardCore.Benchmarks;
using CrestApps.OrchardCore.Benchmarks.ProfessionalServices;
using CrestApps.OrchardCore.Benchmarks.ProfessionalServices.ReferenceData;

// No arguments: the string-building benchmarks, as before.
// "professional-services-data [scale] [seed]": generate the professional services reference data set (plan section 23) and print its counts and timing.
// Anything else: BenchmarkDotNet's switcher, for example "--filter *ProfessionalServicesReferenceData*".
if (args.Length == 0)
{
    BenchmarkRunner.Run<StringBuilderBenchmarks>();
}
else if (string.Equals(args[0], "professional-services-data", StringComparison.OrdinalIgnoreCase))
{
    var scale = args.Length > 1 ? double.Parse(args[1], CultureInfo.InvariantCulture) : 1;
    var seed = args.Length > 2 ? int.Parse(args[2], CultureInfo.InvariantCulture) : ProfessionalServicesReferenceDataGenerator.DefaultSeed;

    ProfessionalServicesReferenceDataSummary.Write(ProfessionalServicesReferenceDataGenerator.Create(scale, seed), Console.Out);
}
else
{
    BenchmarkSwitcher.FromAssembly(typeof(StringBuilderBenchmarks).Assembly).Run(args);
}
