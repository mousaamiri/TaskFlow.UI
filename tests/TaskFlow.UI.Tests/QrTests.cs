using TaskFlow.UI.Security;
using Xunit;

namespace TaskFlow.UI.Tests;

public sealed class QrPayloadTests
{
    private static readonly Guid UserId = Guid.Parse("12345678-1234-1234-1234-123456789abc");

    [Fact]
    public void ForUser_ProducesExactPayload()
    {
        Assert.Equal("taskflow:user:12345678-1234-1234-1234-123456789abc", QrPayload.ForUser(UserId));
    }

    [Fact]
    public void TryParse_AcceptsValidPayload()
    {
        Assert.True(QrPayload.TryParseUserId(QrPayload.ForUser(UserId), out var parsed));
        Assert.Equal(UserId, parsed);
    }

    [Fact]
    public void TryParse_AcceptsUppercaseGuid()
    {
        Assert.True(QrPayload.TryParseUserId("taskflow:user:12345678-1234-1234-1234-123456789ABC", out var parsed));
        Assert.Equal(UserId, parsed);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("otpauth://totp/TaskFlow?secret=ABCDEF")]
    [InlineData("https://evil.example/taskflow:user:12345678-1234-1234-1234-123456789abc")]
    [InlineData("taskflow:user:00000000-0000-0000-0000-000000000000")]
    [InlineData("taskflow:user:not-a-guid")]
    [InlineData("taskflow:user:12345678-1234-1234-1234-123456789abc-extra")]
    [InlineData("TASKFLOW:USER:12345678-1234-1234-1234-123456789abc")]
    [InlineData("12345678-1234-1234-1234-123456789abc")]
    public void TryParse_RejectsEverythingElse(string? content)
    {
        Assert.False(QrPayload.TryParseUserId(content, out var parsed));
        Assert.Equal(Guid.Empty, parsed);
    }
}

public sealed class QrScannerAssetTests
{
    private static string ScannerScript()
    {
        var root = AppContext.BaseDirectory;
        for (var directory = new DirectoryInfo(root); directory is not null; directory = directory.Parent)
        {
            var candidate = Path.Combine(directory.FullName, "src", "TaskFlow.UI", "wwwroot", "js", "qr-scanner.js");
            if (File.Exists(candidate))
            {
                return File.ReadAllText(candidate);
            }
        }

        throw new FileNotFoundException("qr-scanner.js not found relative to test output.");
    }

    [Fact]
    public void Scanner_EnforcesExactPayloadFormat_AndRejectsEmptyGuid()
    {
        var script = ScannerScript();
        Assert.Contains("const USER_PREFIX = \"taskflow:user:\";", script);
        Assert.Contains("const EMPTY_GUID = \"00000000-0000-0000-0000-000000000000\";", script);
        Assert.Contains("export function parseUserIdPayload", script);
        Assert.Contains("rest.toLowerCase() === EMPTY_GUID", script);
    }

    [Fact]
    public void Scanner_UsesRearCamera_WithBarcodeDetectorAndLocalJsQrFallback()
    {
        var script = ScannerScript();
        Assert.Contains("facingMode: { ideal: \"environment\" }", script);
        Assert.Contains("BarcodeDetector", script);
        Assert.Contains("window.jsQR", script);
        Assert.Contains("navigator.mediaDevices.getUserMedia", script);
    }

    [Fact]
    public void Scanner_StopsEveryTrack_AndCleansUpOnCloseCancelAndPageHide()
    {
        var script = ScannerScript();
        Assert.Contains("for (const track of stream.getTracks())", script);
        Assert.Contains("track.stop();", script);
        Assert.Contains("dialog.addEventListener(\"close\", stopCamera)", script);
        Assert.Contains("dialog.addEventListener(\"cancel\", stopCamera)", script);
        Assert.Contains("window.addEventListener(\"pagehide\", stopCamera)", script);
        Assert.Contains("document.visibilityState === \"hidden\"", script);
    }

    [Fact]
    public void Scanner_FillsOnlyTheTargetInput_WithoutSubmitting()
    {
        var script = ScannerScript();
        Assert.Contains("input.value = userId;", script);
        Assert.Contains("input.dispatchEvent(new Event(\"input\", { bubbles: true }))", script);
        Assert.DoesNotContain("form.submit", script);
        Assert.DoesNotContain("location.href", script);
    }
}
