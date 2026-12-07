using FlowClone.Audio;

namespace FlowClone.Tests;

/// <summary>Integration tests against the real Windows Core Audio endpoints.</summary>
public class AudioDeviceServiceTests
{
    [Fact]
    public void EnumeratesActiveCaptureEndpoints()
    {
        using var service = new AudioDeviceService();
        var devices = service.GetCaptureDevices();

        Assert.True(devices.Count > 0, "Expected at least one active capture endpoint.");
        Assert.All(devices, device =>
        {
            Assert.False(string.IsNullOrWhiteSpace(device.Id));
            Assert.False(string.IsNullOrWhiteSpace(device.Name));
        });

        Assert.Single(devices, device => device.IsDefault);
    }

    [Fact]
    public void ResolvesDefaultAndExplicitEndpoint()
    {
        using var service = new AudioDeviceService();
        var devices = service.GetCaptureDevices();
        var first = devices.First();

        using var defaultDevice = service.ResolveDevice(null);
        using var explicitDevice = service.ResolveDevice(first.Id);

        Assert.False(string.IsNullOrWhiteSpace(defaultDevice.FriendlyName));
        Assert.Equal(first.Id, explicitDevice.ID);
    }

    [Fact]
    public void ResolvesExplicitNonDefaultEndpoint()
    {
        using var service = new AudioDeviceService();
        var selected = service.GetCaptureDevices().FirstOrDefault(device => !device.IsDefault);

        if (selected is null)
        {
            return;
        }

        using var explicitDevice = service.ResolveDevice(selected.Id);

        Assert.Equal(selected.Id, explicitDevice.ID, ignoreCase: true);
    }

    [Fact]
    public void UnknownEndpoint_ThrowsFriendlyError()
    {
        using var service = new AudioDeviceService();

        var exception = Assert.Throws<AudioDeviceUnavailableException>(
            () => service.ResolveDevice("{0.0.1.00000000}.{does-not-exist}"));

        Assert.Contains("microphone", exception.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void ActiveSavedEndpoint_IsUsedWithoutFallback()
    {
        using var service = new AudioDeviceService();
        var selected = service.GetCaptureDevices().First();

        var endpoint = service.OpenCaptureEndpoint(selected.Id);
        try
        {
            Assert.Equal(selected.Id, endpoint.Id, ignoreCase: true);
            Assert.False(endpoint.UsedFallback);
            Assert.Null(endpoint.FallbackNote);
        }
        finally
        {
            endpoint.Device.Dispose();
        }
    }

    [Fact]
    public void MissingSavedEndpoint_FallsBackInsteadOfFailing()
    {
        using var service = new AudioDeviceService();

        var endpoint = service.OpenCaptureEndpoint("{0.0.1.00000000}.{does-not-exist}");
        try
        {
            Assert.True(endpoint.UsedFallback);
            Assert.False(string.IsNullOrWhiteSpace(endpoint.Id));
            Assert.False(string.IsNullOrWhiteSpace(endpoint.Name));
            Assert.NotNull(endpoint.FallbackNote);
            Assert.Contains("saved microphone", endpoint.FallbackNote, StringComparison.OrdinalIgnoreCase);
        }
        finally
        {
            endpoint.Device.Dispose();
        }
    }

    [Fact]
    public void WindowsDefault_IsUsedWithoutFallback()
    {
        using var service = new AudioDeviceService();

        var endpoint = service.OpenCaptureEndpoint(null);
        try
        {
            Assert.False(endpoint.UsedFallback);
            Assert.False(string.IsNullOrWhiteSpace(endpoint.Id));
        }
        finally
        {
            endpoint.Device.Dispose();
        }
    }

    [Fact]
    public void MutedInput_IsReportedWithoutChangingIt()
    {
        var problem = AudioDeviceService.CheckInputVolume(muted: true, volume: 0.8f, out var needsRaise);

        Assert.NotNull(problem);
        Assert.Contains("muted", problem, StringComparison.OrdinalIgnoreCase);
        Assert.False(needsRaise);
    }

    [Theory]
    [InlineData(0f)]
    [InlineData(0.001f)]
    public void ZeroInputVolume_IsMarkedForRepair(float volume)
    {
        var problem = AudioDeviceService.CheckInputVolume(muted: false, volume: volume, out var needsRaise);

        Assert.Null(problem);
        Assert.True(needsRaise);
    }

    [Theory]
    [InlineData(0.002f)]
    [InlineData(0.01f)]
    [InlineData(0.5f)]
    [InlineData(1f)]
    public void UsableInputVolume_IsNotRepaired(float volume)
    {
        var problem = AudioDeviceService.CheckInputVolume(muted: false, volume: volume, out var needsRaise);

        Assert.Null(problem);
        Assert.False(needsRaise);
    }
}
