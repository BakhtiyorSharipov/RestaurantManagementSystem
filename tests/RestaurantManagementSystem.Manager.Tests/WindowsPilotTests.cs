using RestaurantManagementSystem.Operations.Core;
using Rms.Staging;

namespace RestaurantManagementSystem.Manager.Tests;

public class WindowsPilotTests
{
    [Theory]
    [InlineData("192.168.9.41", 24, "192.168.9.0/24")]
    [InlineData("10.4.7.255", 23, "10.4.6.0/23")]
    [InlineData("172.31.254.11", 12, "172.16.0.0/12")]
    [InlineData("192.168.1.1", 15, null)]
    [InlineData("172.16.1.1", 11, null)]
    [InlineData("172.32.1.1", 24, null)]
    [InlineData("10.0.0.1", 7, null)]
    [InlineData("10.0.0.1", 31, null)]
    [InlineData("10.1", 24, null)]
    [InlineData("::1", 24, null)]
    [InlineData("169.254.1.1", 16, null)]
    public void OnlyCanonicalPrivateSubnets(string ip, int bits, string? expected) =>
        Assert.Equal(expected, LanPolicy.Network(ip, bits));

    [Fact]
    public void RequireExactPrivateAdapter()
    {
        Assert.True(LanPolicy.SafeAdapter("Беспроводная сеть", true));
        Assert.False(LanPolicy.SafeAdapter("Wi-Fi", false));
        foreach (var name in new[] { "", "*", "LAN?", "[Wi-Fi]", "LAN,VPN" })
            Assert.False(LanPolicy.SafeAdapter(name, true));
    }

    [Theory]
    [InlineData("Backup", "02:15-Rotate")]
    [InlineData("Backup", "00:00-Keep")]
    [InlineData("Staging", "Deploy")]
    [InlineData("Images", "Both")]
    [InlineData("Images", "Production")]
    [InlineData("Images", "Staging")]
    public void StrictJobRoundTrip(string id, string options)
    {
        var line = $"--scheduled {id} {options} {new string('A',id == "Backup" ? 128 : 64)}";
        Assert.Equal(line, NativeJob.Parse(line.Split(' ')).Arguments);
        Assert.Throws<InvalidDataException>(() => NativeJob.Parse((line + " extra").Split(' ')));
        Assert.Throws<InvalidDataException>(() => NativeJob.Parse(line[..^1].Split(' ')));
        Assert.Throws<InvalidDataException>(() => NativeJob.Parse(line.Replace(options, "24:00-Keep").Split(' ')));
    }

    [Fact]
    public void PinBindsRunnerScopeAndRelevantComposeFiles()
    {
        var dir = Directory.CreateTempSubdirectory();
        try
        {
            var exe = Path.Combine(dir.FullName, "runner.exe");
            var compose = Path.Combine(dir.FullName, "docker-compose.staging.yml");
            File.WriteAllText(exe, "fixture");
            File.WriteAllText(compose, "first");
            string Pin(string scope) => NativeJob.Digest(dir.FullName, exe, Job.Images, scope);
            var original = Pin("Both");
            Assert.NotEqual(original, Pin("Staging"));
            File.WriteAllText(compose, "second");
            Assert.NotEqual(original, Pin("Both"));
            var second = Pin("Both");
            File.AppendAllText(exe, "changed");
            Assert.NotEqual(second, Pin("Both"));
        }
        finally { dir.Delete(true); }
    }
}
