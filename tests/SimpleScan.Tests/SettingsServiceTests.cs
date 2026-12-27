using SimpleScan.Core.Configuration;
using SimpleScan.Core.Models;

namespace SimpleScan.Tests;

public class SettingsServiceTests
{
    [Fact]
    public void LoadSettings_DefaultValues_AreCorrect()
    {
        string tempPath = Path.Combine(Path.GetTempPath(), $"settings_{Guid.NewGuid():N}.json");
        try
        {
            var service = new SettingsService(tempPath);
            var settings = service.LoadSettings();

            Assert.Equal(300, settings.Dpi);
            Assert.Equal(ScanColorMode.Color, settings.ColorMode);
            Assert.True(settings.EnableOcr);
            Assert.True(settings.PromptSaveLocation);
            Assert.NotEmpty(settings.DefaultSaveDirectory);
        }
        finally
        {
            if (File.Exists(tempPath)) File.Delete(tempPath);
        }
    }

    [Fact]
    public void Dpi200_SurvivesSaveLoadAndValidate()
    {
        string tempPath = Path.Combine(Path.GetTempPath(), $"settings_{Guid.NewGuid():N}.json");
        try
        {
            var service = new SettingsService(tempPath);
            var settings = new ScanSettings { Dpi = 200 };

            Assert.True(service.SaveSettings(settings));

            var loaded = service.LoadSettings();
            SettingsService.Validate(loaded);

            // 200 used to be dropped back to 300 because it was missing from the offered list.
            Assert.Equal(200, loaded.Dpi);
        }
        finally
        {
            if (File.Exists(tempPath)) File.Delete(tempPath);
        }
    }

    [Fact]
    public void Dpi1200_SurvivesSaveLoadAndValidate()
    {
        string tempPath = Path.Combine(Path.GetTempPath(), $"settings_{Guid.NewGuid():N}.json");
        try
        {
            var service = new SettingsService(tempPath);
            var settings = new ScanSettings { Dpi = 1200 };

            Assert.True(service.SaveSettings(settings));

            var loaded = service.LoadSettings();
            SettingsService.Validate(loaded);

            Assert.Equal(1200, loaded.Dpi);
        }
        finally
        {
            if (File.Exists(tempPath)) File.Delete(tempPath);
        }
    }

    [Fact]
    public void Validate_ReplacesValuesTheAppDoesNotOffer()
    {
        var settings = new ScanSettings
        {
            Dpi = 1234,
            Theme = "purple",
            Backdrop = "cardboard",
            ImageFormat = "tiff",
            JpegQuality = 500
        };

        SettingsService.Validate(settings);

        Assert.Equal(300, settings.Dpi);
        Assert.Equal("system", settings.Theme);
        Assert.Equal("micaalt", settings.Backdrop);
        Assert.Equal("jpg", settings.ImageFormat);
        Assert.Equal(100, settings.JpegQuality);
    }

    [Fact]
    public void SaveSettings_PersistsModifiedValues()
    {
        string tempPath = Path.Combine(Path.GetTempPath(), $"settings_{Guid.NewGuid():N}.json");
        try
        {
            var service = new SettingsService(tempPath);
            var settings = new ScanSettings
            {
                Dpi = 600,
                ColorMode = ScanColorMode.Grayscale,
                EnableOcr = false,
                PromptSaveLocation = false,
                SelectedDeviceId = "WIA-DEVICE-1234"
            };

            service.SaveSettings(settings);

            var loaded = service.LoadSettings();
            Assert.Equal(600, loaded.Dpi);
            Assert.Equal(ScanColorMode.Grayscale, loaded.ColorMode);
            Assert.False(loaded.EnableOcr);
            Assert.False(loaded.PromptSaveLocation);
            Assert.Equal("WIA-DEVICE-1234", loaded.SelectedDeviceId);
        }
        finally
        {
            if (File.Exists(tempPath)) File.Delete(tempPath);
        }
    }
}
