using System.Linq;
using BenchmarkDotNet.Running;

namespace Platform.Data.Doublets.Benchmarks
{
    class Program
    {
        static int Main(string[] args)
        {
            var summaries = BenchmarkSwitcher.FromTypes(new[] { typeof(CountBenchmarks), typeof(LinkStructBenchmarks), typeof(SharedEndpointBenchmarks) })
                .Run(args.Length == 0 ? new[] { "--filter", "*" } : args);
            return summaries.Any(summary => summary.HasCriticalValidationErrors || summary.Reports.Any(report => !report.Success)) ? 1 : 0;
        }
    }
}
