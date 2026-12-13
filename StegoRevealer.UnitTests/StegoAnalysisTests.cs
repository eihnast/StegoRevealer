using System.Collections.Concurrent;
using StegoRevealer.StegoCore.AnalysisMethods.ChiSquareAnalysis;
using StegoRevealer.StegoCore.AnalysisMethods.ComplexAnalysis;
using StegoRevealer.StegoCore.AnalysisMethods.KochZhaoAnalysis;
using StegoRevealer.StegoCore.AnalysisMethods.RsMethod;
using StegoRevealer.StegoCore.AnalysisMethods.SamplePairAnalysis;
using StegoRevealer.StegoCore.AnalysisMethods.ZhilkinCompressionAnalysis;
using StegoRevealer.StegoCore.ImageHandlerLib;
using StegoRevealer.StegoCore.CommonLib.ScTypes;
using StegoRevealer.StegoCore.StegoMethods.KochZhao;

namespace StegoRevealer.StegoCore.ModuleTests;

[TestClass]
public class StegoAnalysisTests
{
    private const double VolumeTolerance = 0.00000001;

    [TestMethod]
    public void ComplexAnalysisDecisionTest()
    {
        string path = Path.Combine(Helper.GetAssemblyDir(), "TestData", "SA_img2.png");
        using var image = new ImageHandler(path);
        var analyser = new ComplexSaMethodAnalyser(image);
        var result = analyser.Analyse();

        Assert.IsTrue(result.MethodSuccessful, result.ToString());
        Assert.IsNotNull(result.DecisionFeatures);
        Assert.IsTrue(double.IsFinite(result.DecisionScore));
        Assert.AreEqual(result.DecisionScore > 0, result.IsHidingDetected);

        Assert.IsNull(result.DecisionProbability);
    }

    [TestMethod]
    public void ComplexDecisionIsUnavailableForUniformImage()
    {
        string path = Path.Combine(Helper.GetAssemblyDir(), "TestData", "SA_img2.png");
        using var image = new ImageHandler(path);
        image.GetScImage().EditPixelRows((_, row) => row.Fill(new ScPixel(0, 0, 0)));

        var result = new ComplexSaMethodAnalyser(image).Analyse();

        Assert.IsTrue(result.ChiSquareHorizontalResult.MethodSuccessful);
        Assert.IsFalse(result.ChiSquareHorizontalResult.HasVolumeEstimate);
        Assert.IsFalse(result.MethodSuccessful);
        Assert.IsTrue(result.InsufficientData);
        Assert.IsNull(result.HidingDecision);
        Assert.IsNull(result.ScoreEstimate);
    }

    [TestMethod]
    public void ChiSquareVisualizationIsExcludedFromClipboardJson()
    {
        string path = Path.Combine(Helper.GetAssemblyDir(), "TestData", "SA_img2.png");
        using var image = new ImageHandler(path);
        var analyser = new ChiSquareAnalyser(new ChiSquareParameters(image) { Visualize = true });
        var result = analyser.Analyse();

        using var preview = result.Image;
        Assert.IsNotNull(preview, result.ToString());

        var json = Newtonsoft.Json.Linq.JObject.FromObject(result);
        Assert.IsNull(json["Image"]);
        Assert.IsNotNull(json["MessageRelativeVolume"]);
    }

    [TestMethod]
    public void ChiSquareUsesCombinedHistogramByDefault()
    {
        string path = Path.Combine(Helper.GetAssemblyDir(), "TestData", "SA_img2.png");
        using var image = new ImageHandler(path);
        var analyser = new ChiSquareAnalyser(image);
        var result = analyser.Analyse();

        Assert.IsFalse(analyser.Params.UseSeparateChannelsCalc);
        Assert.IsTrue(analyser.Params.UseUnitedCnum);
        Assert.IsTrue(result.HasVolumeEstimate, result.ToString());
        Assert.IsNull(result.MessageRelativeVolumesByChannels);
    }

    [TestMethod]
    public void ComplexDecisionJsonDistinguishesFailedAndNegativeResults()
    {
        var result = new ComplexSaMethodResult { MethodSuccessful = false };
        var options = new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web);
        var api = System.Text.Json.JsonSerializer.SerializeToElement(result, options);
        var clipboard = Newtonsoft.Json.Linq.JObject.FromObject(result);
        Assert.AreEqual(System.Text.Json.JsonValueKind.Null, api.GetProperty("isHidingDetected").ValueKind);
        Assert.AreEqual(System.Text.Json.JsonValueKind.Null, api.GetProperty("decisionScore").ValueKind);
        Assert.AreEqual(Newtonsoft.Json.Linq.JTokenType.Null, clipboard["IsHidingDetected"]!.Type);
        Assert.AreEqual(Newtonsoft.Json.Linq.JTokenType.Null, clipboard["DecisionScore"]!.Type);

        result.MethodSuccessful = true;
        result.DecisionScore = -1;
        api = System.Text.Json.JsonSerializer.SerializeToElement(result, options);
        Assert.IsFalse(api.GetProperty("isHidingDetected").GetBoolean());
        Assert.AreEqual(-1.0, api.GetProperty("decisionScore").GetDouble());
    }

    [TestMethod]
    public void KochZhaoShortIntervalIsOnlyDiagnostic()
    {
        string path = Path.Combine(Helper.GetAssemblyDir(), "TestData", "HandlerCloningTest.png");
        using var image = new ImageHandler(path);
        var result = new KzhaAnalyser(image).Analyse();

        Assert.IsTrue(result.MethodSuccessful, result.ToString());
        Assert.AreEqual(9, result.ShortIntervalBits);
        Assert.IsFalse(result.SuspiciousIntervalIsFound);
        Assert.AreEqual(0, result.MessageBitsVolume);
        Assert.IsNull(result.SuspiciousInterval);
        Assert.IsNull(result.ExtractedData);
    }

    [TestMethod]
    public void StegoAnalysisCommonTest()
    {
        var imgNames = new List<string>() { "SA_img1.png", "SA_img2.png", "SA_img3.png", "SA_img4.png", "SA_img5.png" };
        var chiSquareResults = new ConcurrentDictionary<string, ChiSquareResult>();
        var rsResults = new ConcurrentDictionary<string, RsResult>();
        var kzhaResults = new ConcurrentDictionary<string, KzhaResult>();

        var imgAnalysisTasks = new List<Task>();
        foreach (var imgName in imgNames)
        {
            imgAnalysisTasks.Add(Task.Run(() =>
            {
                string imagePath = Path.Combine(Helper.GetAssemblyDir(), "TestData", imgName);
                using var img = new ImageHandler(imagePath);

                // Эталонные значения ниже включают оценки каждого канала.
                var chiSqrAnalyser = new ChiSquareAnalyser(new ChiSquareParameters(img) { UseSeparateChannelsCalc = true });
                Assert.IsTrue(chiSqrAnalyser.Params.NormalizeExpectedFrequencies,
                    "Нормировка CSA должна быть включена по умолчанию.");
                var rsAnalyser = new RsAnalyser(img);
                var kzhaAnalyser = new KzhaAnalyser(img);
                kzhaAnalyser.Params.SearchMethod = KzhaSearchMethod.Hybrid;

                var analysisTasks = new List<Task>()
                {
                    Task.Run(() => chiSquareResults.AddOrUpdate(imgName, chiSqrAnalyser.Analyse(), (name, result) => result)),
                    Task.Run(() => rsResults.AddOrUpdate(imgName, rsAnalyser.Analyse(), (name, result) => result)),
                    Task.Run(() => kzhaResults.AddOrUpdate(imgName, kzhaAnalyser.Analyse(), (name, result) => result))
                };

                foreach (var task in analysisTasks)
                    task.Wait();
            }));
        }

        foreach (var task in imgAnalysisTasks)
            task.Wait();

        var chiSquareExpectedResults = new Dictionary<string, ChiSquareResult>()
        {
            {
                "SA_img1.png",
                new ChiSquareResult
                {
                    MessageRelativeVolume = 1.00000000,
                    MessageRelativeVolumesByChannels = new()
                    {
                        { ImgChannel.Red, 1.00000000 },
                        { ImgChannel.Green, 1.00000000 },
                        { ImgChannel.Blue, 1.00000000 },
                    }
                }
            },
            {
                "SA_img2.png",
                new ChiSquareResult
                {
                    MessageRelativeVolume = 0.00083542,
                    MessageRelativeVolumesByChannels = new()
                    {
                        { ImgChannel.Red, 0.00000000 },
                        { ImgChannel.Green, 0.00000000 },
                        { ImgChannel.Blue, 0.00250627 },
                    }
                }
            },
            {
                "SA_img3.png",
                new ChiSquareResult
                {
                    MessageRelativeVolume = 0.48564815,
                    MessageRelativeVolumesByChannels = new()
                    {
                        { ImgChannel.Red, 0.03333333 },
                        { ImgChannel.Green, 0.42361111 },
                        { ImgChannel.Blue, 1.00000000 },
                    }
                }
            },
            {
                "SA_img4.png",
                new ChiSquareResult
                {
                    MessageRelativeVolume = 1.00000000,
                    MessageRelativeVolumesByChannels = new()
                    {
                        { ImgChannel.Red, 1.00000000 },
                        { ImgChannel.Green, 1.00000000 },
                        { ImgChannel.Blue, 1.00000000 },
                    }
                }
            },
            {
                "SA_img5.png",
                new ChiSquareResult
                {
                    MessageRelativeVolume = 0.50277778,
                    MessageRelativeVolumesByChannels = new()
                    {
                        { ImgChannel.Red, 0.60277778 },
                        { ImgChannel.Green, 0.63333333 },
                        { ImgChannel.Blue, 0.27222222 },
                    }
                }
            },
        };
        var rsExpectedResults = new Dictionary<string, RsResult>()
        {
            {
                "SA_img1.png",
                new RsResult
                {
                    MessageRelativeVolume = 0.55134192,
                    MessageRelativeVolumesByChannels = new()
                    {
                        { ImgChannel.Red, 0.33784510 },
                        { ImgChannel.Green, 1.00000000 },
                        { ImgChannel.Blue, 0.31618065 },
                    }
                }
            },
            {
                "SA_img2.png",
                new RsResult
                {
                    MessageRelativeVolume = 0.52661875,
                    MessageRelativeVolumesByChannels = new()
                    {
                        { ImgChannel.Red, 0.52898100 },
                        { ImgChannel.Green, 0.51276051 },
                        { ImgChannel.Blue, 0.53811473 },
                    }
                }
            },
            {
                "SA_img3.png",
                new RsResult
                {
                    MessageRelativeVolume = 0.83482207,
                    MessageRelativeVolumesByChannels = new()
                    {
                        { ImgChannel.Red, 0.83053123 },
                        { ImgChannel.Green, 0.84600254 },
                        { ImgChannel.Blue, 0.82793244 },
                    }
                }
            },
            {
                "SA_img4.png",
                new RsResult
                {
                    MessageRelativeVolume = 0.76224858,
                    MessageRelativeVolumesByChannels = new()
                    {
                        { ImgChannel.Red, 0.64861064 },
                        { ImgChannel.Green, 1.00000000 },
                        { ImgChannel.Blue, 0.63813510 },
                    }
                }
            },
            {
                "SA_img5.png",
                new RsResult
                {
                    MessageRelativeVolume = 0.54538364,
                    MessageRelativeVolumesByChannels = new()
                    {
                        { ImgChannel.Red, 0.32176752 },
                        { ImgChannel.Green, 1.00000000 },
                        { ImgChannel.Blue, 0.31438340 },
                    }
                }
            },
        };
        var kzhaExpectedResults = new Dictionary<string, KzhaResult>()
        {
            {
                "SA_img1.png",
                new KzhaResult
                {
                    SuspiciousIntervalIsFound = false,
                    MessageBitsVolume = 0,
                    Threshold = 0.00000000,
                    DetectionLevel = 0.00000000
                }
            },
            {
                "SA_img2.png",
                new KzhaResult
                {
                    SuspiciousIntervalIsFound = true,
                    MessageBitsVolume = 872,
                    Threshold = 83.52094622,
                    DetectionLevel = 84.05243285,
                    SuspiciousInterval = (0, 871),
                    Coefficients = new ScIndexPair(3, 4)
                }
            },
            {
                "SA_img3.png",
                new KzhaResult
                {
                    SuspiciousIntervalIsFound = true,
                    MessageBitsVolume = 1776,
                    Threshold = 78.29157431,
                    DetectionLevel = 80.33472581,
                    SuspiciousInterval = (0, 1775),
                    Coefficients = new ScIndexPair(3, 4)
                }
            },
            {
                "SA_img4.png",
                new KzhaResult
                {
                    SuspiciousIntervalIsFound = false,
                    MessageBitsVolume = 0,
                    Threshold = 0.00000000,
                    DetectionLevel = 0.00000000
                }
            },
            {
                "SA_img5.png",
                new KzhaResult
                {
                    SuspiciousIntervalIsFound = true,
                    MessageBitsVolume = 792,
                    Threshold = 81.19269412,
                    DetectionLevel = 84.53522112,
                    SuspiciousInterval = (0, 791),
                    Coefficients = new ScIndexPair(3, 4)
                }
            },
        };

        foreach (var imgName in imgNames)
        {
            Assert.IsTrue(chiSquareResults[imgName].MethodSuccessful, chiSquareResults[imgName].ToString());
            Assert.IsTrue(rsResults[imgName].MethodSuccessful, rsResults[imgName].ToString());
            Assert.IsTrue(kzhaResults[imgName].MethodSuccessful, kzhaResults[imgName].ToString());
            Assert.AreEqual(chiSquareExpectedResults[imgName].MessageRelativeVolume, chiSquareResults[imgName].MessageRelativeVolume, VolumeTolerance, imgName);
            Assert.AreEqual(rsExpectedResults[imgName].MessageRelativeVolume, rsResults[imgName].MessageRelativeVolume, VolumeTolerance, imgName);
            AssertChannelVolumes(chiSquareExpectedResults[imgName].MessageRelativeVolumesByChannels!, chiSquareResults[imgName].MessageRelativeVolumesByChannels!, imgName);
            AssertChannelVolumes(rsExpectedResults[imgName].MessageRelativeVolumesByChannels, rsResults[imgName].MessageRelativeVolumesByChannels, imgName);
            Assert.AreEqual(kzhaExpectedResults[imgName].SuspiciousIntervalIsFound, kzhaResults[imgName].SuspiciousIntervalIsFound);
            if (kzhaExpectedResults[imgName].SuspiciousIntervalIsFound)
            {
                Assert.AreEqual(kzhaExpectedResults[imgName].MessageBitsVolume, kzhaResults[imgName].MessageBitsVolume);
                Assert.AreEqual(kzhaExpectedResults[imgName].Threshold, kzhaResults[imgName].Threshold, 0.000001, imgName);
                Assert.AreEqual(kzhaExpectedResults[imgName].DetectionLevel, kzhaResults[imgName].DetectionLevel, 0.000001, imgName);
                Assert.AreEqual(kzhaExpectedResults[imgName].SuspiciousInterval, kzhaResults[imgName].SuspiciousInterval, imgName);
                Assert.AreEqual(kzhaExpectedResults[imgName].Coefficients, kzhaResults[imgName].Coefficients, imgName);
            }
        }
    }

    [TestMethod]
    public void SpaMethodTest()
    {
        // 52%, 82%, 0%
        var imgNames = new[] { "SPA_img1.png", "SPA_img2.png", "SPA_img3.png" };
        var spaResults = new ConcurrentDictionary<string, SpaResult>();

        var imgAnalysisTasks = new List<Task>();
        foreach (var imgName in imgNames)
        {
            imgAnalysisTasks.Add(Task.Run(() =>
            {
                string imagePath = Path.Combine(Helper.GetAssemblyDir(), "TestData", imgName);
                using var img = new ImageHandler(imagePath);
                var spaAnalyser = new SpaAnalyser(img);
                spaResults.TryAdd(imgName, spaAnalyser.Analyse());
            }));
        }
        Task.WaitAll(imgAnalysisTasks);

        var spaExpectedResults = new Dictionary<string, SpaResult>()
        {
            {
                "SPA_img1.png",
                new SpaResult
                {
                    MessageRelativeVolume = 0.38772512,
                    MessageRelativeVolumesByChannels = new()
                    {
                        { ImgChannel.Red, 0.38593538 },
                        { ImgChannel.Green, 0.39760426 },
                        { ImgChannel.Blue, 0.37963573 },
                    }
                }
            },
            {
                "SPA_img2.png",
                new SpaResult
                {
                    MessageRelativeVolume = 0.47207431,
                    MessageRelativeVolumesByChannels = new()
                    {
                        { ImgChannel.Red, 0.46213805 },
                        { ImgChannel.Green, 0.48568698 },
                        { ImgChannel.Blue, 0.46839789 },
                    }
                }
            },
            {
                "SPA_img3.png",
                new SpaResult
                {
                    MessageRelativeVolume = 0.02058673,
                    MessageRelativeVolumesByChannels = new()
                    {
                        { ImgChannel.Red, 0.01729114 },
                        { ImgChannel.Green, 0.00621246 },
                        { ImgChannel.Blue, 0.03825660 },
                    }
                }
            },
        };

        Console.WriteLine("SPA results:");
        foreach (var imgName in imgNames)
        {
            Console.WriteLine($"Image: {imgName}");
            Console.WriteLine($"\tAvgHidedDataVolume: {spaResults[imgName].MessageRelativeVolume}");
            foreach (var channel in spaResults[imgName].MessageRelativeVolumesByChannels.Keys)
                Console.WriteLine($"\tChannel: {channel}, Volume: {spaResults[imgName].MessageRelativeVolumesByChannels[channel]}");
        }

        foreach (var imgName in imgNames)
        {
            Assert.IsTrue(spaResults[imgName].MethodSuccessful, spaResults[imgName].ToString());
            Assert.AreEqual(spaExpectedResults[imgName].MessageRelativeVolume, spaResults[imgName].MessageRelativeVolume, VolumeTolerance, imgName);
            foreach (var channel in spaResults[imgName].MessageRelativeVolumesByChannels.Keys)
                Assert.AreEqual(spaExpectedResults[imgName].MessageRelativeVolumesByChannels[channel], spaResults[imgName].MessageRelativeVolumesByChannels[channel], VolumeTolerance, imgName);
        }
    }

    [TestMethod]
    public void ZcaMethodTest()
    {
        // 52%, 82%, 0%
        var imgNames = new[] { "ZCA_img1.png", "ZCA_img2.png", "ZCA_img3.png" };
        var expectedResults = new Dictionary<string, bool>
        {
            { "ZCA_img1.png", false },
            { "ZCA_img2.png", false },
            { "ZCA_img3.png", false }
        };
        var zcaResultsWithOverall = new ConcurrentDictionary<string, ZcaResult>();

        var imgAnalysisTasks = new List<Task>();
        foreach (var imgName in imgNames)
        {
            imgAnalysisTasks.Add(Task.Run(() =>
            {
                string imagePath = Path.Combine(Helper.GetAssemblyDir(), "TestData", imgName);
                using var img = new ImageHandler(imagePath);

                var zcaAnalyser = new ZcaAnalyser(img);
                zcaAnalyser.Params.RandomSeed = 73;  // Фиксируем рандомизацию блоков для воспроизводимости.
                zcaResultsWithOverall.TryAdd(imgName, zcaAnalyser.Analyse());

            }));
        }
        Task.WaitAll(imgAnalysisTasks);

        foreach (string imgName in imgNames)
        {
            var result = zcaResultsWithOverall[imgName];

            Assert.IsTrue(result.MethodSuccessful, result.ToString());

            Assert.AreEqual(expectedResults[imgName], result.IsHidingDetected, imgName);
            Console.WriteLine($"ZCA raw pixels: {imgName}, detected={result.IsHidingDetected}");
        }
    }

    private static void AssertChannelVolumes(Dictionary<ImgChannel, double> expected,
        Dictionary<ImgChannel, double> actual, string imageName)
    {
        CollectionAssert.AreEquivalent(expected.Keys.ToArray(), actual.Keys.ToArray(), imageName);
        foreach (var channel in expected.Keys)
            Assert.AreEqual(expected[channel], actual[channel], VolumeTolerance, $"{imageName}, {channel}");
    }

    [TestMethod]
    public void KochZhaoEndToEndTest()
    {
        const string imgName = "imgForKz3.png";
        const string coveredImgName = "imgForKz3_Hided.png";
        const double hidingVolume = 0.31;
        const double threshold = 70;  // Меньше 70 - ломается полностью правильное автоматическое извлечение при СА
        const int messageSeed = 20261126;

        string imagePath = Path.Combine(Helper.GetAssemblyDir(), "TestData", imgName);
        string temporaryDirectory = Path.Combine(Path.GetTempPath(), "StegoRevealer_KzTest_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(temporaryDirectory);

        try
        {
            using var image = new ImageHandler(imagePath);
            var hider = new KochZhaoHider(image);
            int hidingBytesVolume = (int)(hider.Params.GetAvailableBlocksNum() * hidingVolume / 8);
            const string dictionary = "ABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789abcdefghijklmnopqrstuvwxyz,.-?!";
            var random = new Random(messageSeed);
            var characters = new char[hidingBytesVolume];
            for (int index = 0; index < characters.Length; index++)
                characters[index] = dictionary[random.Next(dictionary.Length)];
            string hidingData = new string(characters);

            hider.Params.Threshold = threshold;
            string outputPath = Path.Combine(temporaryDirectory, coveredImgName);
            var hidingResult = hider.Hide(hidingData, outputPath);
            Assert.IsFalse(hidingResult.AsLog().HasErrors, hidingResult.AsLog().ToString());
            Assert.IsTrue(File.Exists(outputPath), "Covered image file does not exist");

            // При известных параметрах должно извлекаться всё сообщение
            using var coveredImage = new ImageHandler(outputPath);
            var extractor = new KochZhaoExtractor(coveredImage);
            extractor.Params.ToExtractBitLength = hider.Params.DataBitLength;
            string? extractedData = extractor.Extract().GetResultData();
            Assert.AreEqual(hidingData, extractedData);

            // При слепом СА граница может обрезать конец сообщения
            var analyser = new KzhaAnalyser(coveredImage);
            analyser.Params.TryToExtract = true;
            var analysisResult = analyser.Analyse();
            Assert.IsTrue(analysisResult.MethodSuccessful, analysisResult.ToString());
            Assert.IsTrue(analysisResult.SuspiciousIntervalIsFound, "Suspicious interval is not found");
            string? autoExtractedData = analysisResult.ExtractedData;
            Assert.IsFalse(string.IsNullOrEmpty(autoExtractedData), "No auto extracted data");
            Assert.IsTrue(autoExtractedData.StartsWith(hidingData, StringComparison.Ordinal) ||
                hidingData.StartsWith(autoExtractedData, StringComparison.Ordinal), "The automatically extracted prefix does not match");
        }
        finally
        {
            Directory.Delete(temporaryDirectory, recursive: true);
        }
    }
}
