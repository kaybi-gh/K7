using K7.Server.Application.Services;

namespace K7.Server.Application.UnitTests.Services;

public class MachineMetricsReaderTests
{
    [Test]
    public void ParseCpu_ShouldLeaveOutTheIdleTimeAndCountTheProcessors()
    {
        var (ticks, processors) = MachineMetricsReader.ParseCpu("""
            cpu  100 5 45 800 40 0 10 0 7 0
            cpu0 50 2 20 400 20 0 5 0 3 0
            cpu1 50 3 25 400 20 0 5 0 4 0
            intr 12345
            """);

        processors.Should().Be(2);
        ticks.Should().Be(new CpuTicks(160, 1000));
    }

    [Test]
    public void ParseMemory_ShouldCountWhatIsNotAvailable()
    {
        MachineMetricsReader.ParseMemory("MemTotal:       1000 kB\nMemFree:  100 kB\nMemAvailable:    600 kB\n")
            .Should().Be(new MemoryBytes(400 * 1024, 1000 * 1024));
        MachineMetricsReader.ParseMemory("MemTotal: 1000 kB\n").Should().BeNull();
    }

    [Test]
    public void ParseProcess_ShouldReadAfterTheName_WhenItHoldsSpacesAndParentheses()
    {
        const string Stat = "42 (my (odd) app) S 7 42 42 0 -1 4194304 100 0 0 0 250 50 0 0 20 0 8 0 999 123456 300 18446744073709551615";

        var process = MachineMetricsReader.ParseProcess(42, Stat, 4096);

        process!.Value.ParentId.Should().Be(7);
        process.Value.Reading.Should().Be(new ChildProcessReading(42, TimeSpan.FromSeconds(3), 300 * 4096));
    }

    [Test]
    public void FindDescendants_ShouldFollowTheProgramsStartedByAProgram()
    {
        (int, ChildProcessReading)[] processes = [(1, Process(10)), (10, Process(20)), (20, Process(30)), (1, Process(40))];

        MachineMetricsReader.FindDescendants(10, processes).Select(p => p.Id).Should().Equal(20, 30);
    }

    [Test]
    public void Read_ShouldKnowThisMachine()
    {
        var reading = new MachineMetricsReader().Read();

        reading.ProcessorCount.Should().BePositive();
        if (!OperatingSystem.IsWindows() && !OperatingSystem.IsLinux())
            return;

        reading.Cpu!.Value.Total.Should().BeGreaterThan(reading.Cpu.Value.Busy);
        reading.Memory!.Value.Total.Should().BeGreaterThan(reading.Memory.Value.Used);
    }

    [Test]
    public void ComputeCpuPercent_ShouldAddTheProgramsK7Started()
    {
        var start = DateTime.UtcNow;
        var before = Sample(start, 10, new() { [1] = 5, [2] = 50 }, new CpuTicks(100, 1000));
        var now = Sample(start.AddSeconds(10), 12, new() { [1] = 9, [3] = 2 }, new CpuTicks(400, 1500));

        // 2 s of K7, 4 s of a program that goes on, 2 s of a new one, over 10 s of 4 processors.
        ServerMetricsCollector.ComputeCpuPercent(before, now, 4).Should().Be((20d, 60d));
    }

    [Test]
    public void ComputeCpuPercent_ShouldNeverShowMoreForK7ThanForTheMachine()
    {
        var start = DateTime.UtcNow;
        var before = Sample(start, 0, [], new CpuTicks(0, 1000));
        var now = Sample(start.AddSeconds(10), 5, [], new CpuTicks(10, 2000));

        ServerMetricsCollector.ComputeCpuPercent(before, now, 1).Should().Be((50d, 50d));
    }

    private static ChildProcessReading Process(int id) => new(id, TimeSpan.Zero, 0);

    private static CpuSample Sample(DateTime at, double process, Dictionary<int, double> children, CpuTicks machine) =>
        new(at, TimeSpan.FromSeconds(process), children.ToDictionary(c => c.Key, c => TimeSpan.FromSeconds(c.Value)), machine);
}
