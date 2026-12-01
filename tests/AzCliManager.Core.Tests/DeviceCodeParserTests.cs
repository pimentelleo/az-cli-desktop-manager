using AzCliManager.Core.Parsing;

namespace AzCliManager.Core.Tests;

public class DeviceCodeParserTests
{
    [Fact]
    public void TryParse_ExtractsStandardAzureDeviceCodeChallenge()
    {
        const string line =
            "WARNING: To sign in, use a web browser to open the page https://microsoft.com/devicelogin and enter the code F8K2M9Q4P to authenticate.";

        var challenge = DeviceCodeParser.TryParse(line);

        Assert.NotNull(challenge);
        Assert.Equal("https://microsoft.com/devicelogin", challenge.VerificationUrl);
        Assert.Equal("F8K2M9Q4P", challenge.UserCode);
    }

    [Fact]
    public void TryParse_HandlesSovereignCloudUrlAndAnsiSequences()
    {
        const string line =
            "\x1B[33mTo sign in, use a web browser to open the page https://login.microsoftonline.us/devicelogin.\nEnter the code AB12CD34E to authenticate.\x1B[0m";

        var challenge = DeviceCodeParser.TryParse(line);

        Assert.NotNull(challenge);
        Assert.Equal("https://login.microsoftonline.us/devicelogin", challenge.VerificationUrl);
        Assert.Equal("AB12CD34E", challenge.UserCode);
    }

    [Fact]
    public void TryParse_ReturnsNullForUnrelatedText()
    {
        Assert.Null(DeviceCodeParser.TryParse("WARNING: Refreshing accounts..."));
    }
}
