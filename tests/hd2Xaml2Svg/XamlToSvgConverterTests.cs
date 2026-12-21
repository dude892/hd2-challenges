using System.Globalization;
using System.IO;
using System.Text.Json;
using System.Xml.Linq;
using Xunit;

namespace Hd2Xaml2Svg.Tests;

public sealed class XamlToSvgConverterTests
{
    private const string PlaceholderCanvas = """
        <Canvas Width="256" Height="256">
          <Path Fill="#FFFF00FF" Data="F1M0,0h128v128h-128z" Stretch="Fill" Height="128" Width="128" Canvas.Left="0" Canvas.Top="0" />
          <Path Fill="#FF000000" Data="F1M128,0h128v128h-128z" Stretch="Fill" Height="128" Width="128" Canvas.Left="128" Canvas.Top="0" />
          <Path Fill="#FF000000" Data="F1M0,128h128v128h-128z" Stretch="Fill" Height="128" Width="128" Canvas.Left="0" Canvas.Top="128" />
          <Path Fill="#FFFF00FF" Data="F1M128,128h128v128h-128z" Stretch="Fill" Height="128" Width="128" Canvas.Left="128" Canvas.Top="128" />
        </Canvas>
        """;

    private static string WriteCanvasInput(TemporaryDirectory directory, string canvas)
    {
        return directory.WriteInput("passive_icons.xaml", $"""
            <ResourceDictionary xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
                                xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml">
              <DataTemplate x:Key="PassiveSample"><Viewbox>{canvas}</Viewbox></DataTemplate>
            </ResourceDictionary>
            """);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ExcludesPlaceholderIconsAndRemovesStaleExports(bool createStaleFile)
    {
        using TemporaryDirectory directory = new();
        string inputPath = WriteCanvasInput(directory, PlaceholderCanvas);
        string outputPath = Path.Combine(directory.Path, "passive", "Sample.svg");
        if (createStaleFile)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(outputPath)!);
            File.WriteAllText(outputPath, "stale");
        }

        XamlToSvgConverter.ProcessXamlFile(inputPath, directory.Path);

        Assert.False(File.Exists(outputPath));
    }

    [Theory]
    [InlineData("color")]
    [InlineData("position")]
    [InlineData("extra-shape")]
    public void ExportsIconsThatOnlyResembleThePlaceholder(string difference)
    {
        using TemporaryDirectory directory = new();
        string canvas = difference switch
        {
            "color" => PlaceholderCanvas.Replace("#FFFF00FF", "#FFFF0000"),
            "position" => PlaceholderCanvas.Replace("Canvas.Left=\"128\"", "Canvas.Left=\"127\""),
            "extra-shape" => PlaceholderCanvas.Replace("</Canvas>", "<Rectangle Width=\"1\" Height=\"1\" /></Canvas>"),
            _ => throw new ArgumentOutOfRangeException(nameof(difference))
        };
        string inputPath = WriteCanvasInput(directory, canvas);

        XamlToSvgConverter.ProcessXamlFile(inputPath, directory.Path);

        Assert.True(File.Exists(Path.Combine(directory.Path, "passive", "Sample.svg")));
    }

    [Theory]
    [InlineData("booster_icons.xaml", "DataTemplate.Icon.Booster.MuscleEnhancement", "booster", "MuscleEnhancement")]
    [InlineData("passive_icons.xaml", "DataTemplate.Icon.HelldiverCustomizationPassiveBonus.ArmorBase", "passive", "ArmorBase")]
    [InlineData("stratagem_icons.xaml", "DataTemplate.Icon.StratagemType.OrbitalShell", "stratagem", "OrbitalShell")]
    [InlineData("difficulty_icons.xaml", "DataTemplate.Icon.DifficultyType.Difficulty10", "difficulty", "10")]
    [InlineData("difficulty_icons.xaml", "Difficulty1", "difficulty", "1")]
    public void ConvertsTemplateKeysToExpectedAssetNames(string fileName, string key, string folder, string name)
    {
        using TemporaryDirectory temporaryDirectory = new();
        string inputPath = temporaryDirectory.WriteInput(fileName, $"""
            <ResourceDictionary xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
                                xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml">
              <DataTemplate x:Key="{key}"><Viewbox><Canvas><Rectangle Width="1" Height="1" /></Canvas></Viewbox></DataTemplate>
            </ResourceDictionary>
            """);

        XamlToSvgConverter.ProcessXamlFile(inputPath, temporaryDirectory.Path);

        Assert.True(File.Exists(Path.Combine(temporaryDirectory.Path, folder, name + ".svg")));
    }

    [Fact]
    public void GeneratedAndHandAuthoredAssetsCoverCatalogSvgReferences()
    {
        DirectoryInfo? root = new(AppContext.BaseDirectory);
        while (root != null && !File.Exists(Path.Combine(root.FullName, "hd2-challenges.slnx")))
            root = root.Parent;
        Assert.NotNull(root);

        string appRoot = Path.Combine(root.FullName, "challenges");
        using TemporaryDirectory temporaryDirectory = new();
        foreach (string kind in new[] { "booster", "passive", "stratagem" })
        {
            XamlToSvgConverter.ProcessXamlFile(Path.Combine(appRoot, "imports", "xaml", kind + "_icons.xaml"), temporaryDirectory.Path);
            string authoredDirectory = Path.Combine(appRoot, "wwwroot", "svgs", kind);
            HashSet<string> assetNames = Directory.EnumerateFiles(Path.Combine(temporaryDirectory.Path, kind), "*.svg")
                .Concat(Directory.Exists(authoredDirectory) ? Directory.EnumerateFiles(authoredDirectory, "*.svg") : [])
                .Select(Path.GetFileName)
                .OfType<string>()
                .ToHashSet(StringComparer.Ordinal);
            using JsonDocument catalog = JsonDocument.Parse(File.ReadAllText(Path.Combine(appRoot, "wwwroot", "data", kind + "s.json")));
            foreach (JsonElement item in catalog.RootElement.EnumerateArray())
            {
                if (!item.TryGetProperty("svg", out JsonElement svg))
                    continue;

                string fileName = svg.GetString()!;
                Assert.True(assetNames.Contains(fileName), $"Missing {kind} SVG: {fileName}");
            }
        }
    }

    [Theory]
    [InlineData("DataTemplate.Icon.StratagemType.CoverGrenadeLauncher")]
    [InlineData("DataTemplate.Icon.StratagemType.FutureIcon")]
    public void AppliesRegisteredBackgroundColorCorrectionAcrossTemplates(string templateKey)
    {
        using TemporaryDirectory temporaryDirectory = new();
        string iconName = templateKey[(templateKey.LastIndexOf('.') + 1)..];
        string inputPath = temporaryDirectory.WriteInput("stratagem_icons.xaml", $$"""
            <ResourceDictionary xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
                                xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml">
              <DataTemplate x:Key="{{templateKey}}">
                <Viewbox><Canvas Width="256" Height="256">
                  <Rectangle Width="256" Height="256" Fill="#FF081901" />
                </Canvas></Viewbox>
              </DataTemplate>
            </ResourceDictionary>
            """);

        XamlToSvgConverter.ProcessXamlFile(inputPath, temporaryDirectory.Path);

        XDocument document = XDocument.Load(Path.Combine(
            temporaryDirectory.Path,
            "stratagem",
            $"{iconName}.svg"));
        XNamespace svg = "http://www.w3.org/2000/svg";
        XElement rectangle = document.Root!.Element(svg + "rect")!;

        Assert.Equal("#364230", rectangle.Attribute("fill")?.Value);
    }

    [Fact]
    public void ConvertsSupportedCanvasShapesAndPreservesAlphaAndTransforms()
    {
        using TemporaryDirectory temporaryDirectory = new();
        string inputPath = temporaryDirectory.WriteInput("stratagem_icons.xaml", """
            <ResourceDictionary xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
                                xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml">
              <DataTemplate x:Key="StratagemSample">
                <Viewbox><Canvas Width="20" Height="10">
                  <Rectangle Width="20" Height="10" Fill="#80FF0000" Canvas.Left="2" />
                  <Ellipse Width="8" Height="4" Fill="Blue" />
                  <Polygon Points="0,0 1,1 2,0" Fill="Green" />
                  <Path Data="F1M 0,0 L 10,10" Fill="White" />
                </Canvas></Viewbox>
              </DataTemplate>
            </ResourceDictionary>
            """);

        XamlToSvgConverter.ProcessXamlFile(inputPath, temporaryDirectory.Path);

        string svgPath = Path.Combine(temporaryDirectory.Path, "stratagem", "Sample.svg");
        XDocument document = XDocument.Load(svgPath);
        XNamespace svg = "http://www.w3.org/2000/svg";
        XElement root = document.Root!;

        Assert.Equal("20", root.Attribute("width")?.Value);
        Assert.Equal("0 0 20 10", root.Attribute("viewBox")?.Value);
        Assert.Equal(4, root.Elements().Count());

        XElement rectangle = root.Element(svg + "g")!.Element(svg + "rect")!;
        Assert.Equal("#FF0000", rectangle.Attribute("fill")?.Value);
        Assert.Equal("0.502", rectangle.Attribute("fill-opacity")?.Value);
        Assert.Equal("translate(2 0)", root.Element(svg + "g")?.Attribute("transform")?.Value);
        Assert.Equal("4", root.Element(svg + "ellipse")?.Attribute("rx")?.Value);
        Assert.Equal("2", root.Element(svg + "ellipse")?.Attribute("ry")?.Value);
        Assert.Equal("0,0 1,1 2,0", root.Element(svg + "polygon")?.Attribute("points")?.Value);
        Assert.Equal("M 0,0 L 10,10", root.Element(svg + "path")?.Attribute("d")?.Value);
        Assert.Equal("nonzero", root.Element(svg + "path")?.Attribute("fill-rule")?.Value);
    }

    [Theory]
    [InlineData("en-US")]
    [InlineData("de-DE")]
    public void FormatsFractionalCanvasDimensionsInvariantly(string cultureName)
    {
        using TemporaryDirectory directory = new();
        string inputPath = WriteCanvasInput(directory, """
            <Canvas Width="49.7715" Height="35.1623"><Rectangle Width="1" Height="1" /></Canvas>
            """);
        CultureInfo originalCulture = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(cultureName);

            XamlToSvgConverter.ProcessXamlFile(inputPath, directory.Path);

            XElement root = XDocument.Load(Path.Combine(directory.Path, "passive", "Sample.svg")).Root!;
            Assert.Equal("49.7715", root.Attribute("width")?.Value);
            Assert.Equal("35.1623", root.Attribute("height")?.Value);
            Assert.Equal("0 0 49.7715 35.1623", root.Attribute("viewBox")?.Value);
        }
        finally
        {
            CultureInfo.CurrentCulture = originalCulture;
        }
    }

    [Fact]
    public void RemovesStaleSvgWhenTemplateHasNoSupportedShapes()
    {
        using TemporaryDirectory temporaryDirectory = new();
        string inputPath = temporaryDirectory.WriteInput("booster_icons.xaml", """
            <ResourceDictionary xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
                                xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml">
              <DataTemplate x:Key="BoosterSample"><Viewbox><Canvas><TextBlock Text="Unsupported" /></Canvas></Viewbox></DataTemplate>
            </ResourceDictionary>
            """);
        string outputDirectory = Path.Combine(temporaryDirectory.Path, "booster");
        Directory.CreateDirectory(outputDirectory);
        string staleSvgPath = Path.Combine(outputDirectory, "Sample.svg");
        File.WriteAllText(staleSvgPath, "stale");

        XamlToSvgConverter.ProcessXamlFile(inputPath, temporaryDirectory.Path);

        Assert.False(File.Exists(staleSvgPath));
    }

    private sealed class TemporaryDirectory : IDisposable
    {
        public string Path { get; } = Directory.CreateTempSubdirectory().FullName;

        public string WriteInput(string fileName, string content)
        {
            string filePath = System.IO.Path.Combine(Path, fileName);
            File.WriteAllText(filePath, content);
            return filePath;
        }

        public void Dispose() => Directory.Delete(Path, recursive: true);
    }
}

public sealed class SvgGalleryGeneratorTests
{
    [Fact]
    public void GalleryEncodesFolderAndFileNamesAndSkipsEmptyFolders()
    {
        string root = Directory.CreateTempSubdirectory().FullName;
        try
        {
            string populatedFolder = Path.Combine(root, "icons&items");
            string emptyFolder = Path.Combine(root, "empty");
            Directory.CreateDirectory(populatedFolder);
            Directory.CreateDirectory(emptyFolder);
            File.WriteAllText(Path.Combine(populatedFolder, "A&B.svg"), "<svg />");

            SvgGalleryGenerator.GenerateGalleries(root);

            string gallery = File.ReadAllText(Path.Combine(populatedFolder, "index.html"));
            Assert.Contains("icons&amp;items SVG Gallery", gallery);
            Assert.Contains("A%26B.svg", gallery);
            Assert.Contains("A&amp;B", gallery);
            Assert.False(File.Exists(Path.Combine(emptyFolder, "index.html")));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }
}
