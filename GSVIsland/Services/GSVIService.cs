using ClassIsland.Core;
using ClassIsland.Core.Abstractions.Services;
using ClassIsland.Core.Abstractions.Services.SpeechService;
using ClassIsland.Core.Attributes;
using ClassIsland.Shared.Helpers;
using GSVIsland.Models;
using GSVIsland.Shared;
using Microsoft.Extensions.Logging;
using System.Security.Cryptography;
using System.Text;

namespace GSVIsland.Services.SpeechService;

[SpeechProviderInfo("classisland.speech.GSVI", "ACGNAI TTS")]
public sealed class GSVIService : ISpeechService
{
    private static readonly string CacheFolderPath =
        Path.Combine(GlobalConstants.PluginConfigFolder, "ACGNAICache");

    private readonly ILogger<GSVIService> _logger;
    private readonly IAudioService _audioService;
    private readonly object _queueLock = new();
    private readonly Queue<SpeechQueueItem> _queue = new();

    private CancellationTokenSource _queueCancellation = new();
    private bool _workerRunning;

    public GSVIService(ILogger<GSVIService> logger, IAudioService audioService)
    {
        _logger = logger;
        _audioService = audioService;
        _logger.LogInformation("ACGNAI TTS 语音服务已初始化。");
    }

    public void EnqueueSpeechQueue(string text)
    {
        if (string.IsNullOrWhiteSpace(text))
            return;

        if (text.Length > 4096)
        {
            _logger.LogWarning("文本长度超过 ACGNAI 单次合成上限（4096），已跳过。");
            return;
        }

        var settings = LoadSettingsSnapshot();
        if (string.IsNullOrWhiteSpace(settings.ApiKey))
        {
            _logger.LogWarning("尚未配置 ACGNAI API Key，无法合成语音。");
            return;
        }

        if (string.IsNullOrWhiteSpace(settings.ModelId) ||
            string.IsNullOrWhiteSpace(settings.Voice))
        {
            _logger.LogWarning("请配置 TTS 模型 ID 和音色后再使用语音服务。");
            return;
        }

        bool startWorker = false;
        lock (_queueLock)
        {
            _queue.Enqueue(new SpeechQueueItem(text, settings));
            if (!_workerRunning)
            {
                _workerRunning = true;
                startWorker = true;
            }
        }

        _logger.LogDebug("已加入 ACGNAI 语音队列，文本长度：{Length}", text.Length);
        if (startWorker)
            _ = ProcessQueueAsync(_queueCancellation.Token);
    }

    public void ClearSpeechQueue()
    {
        CancellationTokenSource previousCancellation;

        lock (_queueLock)
        {
            previousCancellation = _queueCancellation;
            _queueCancellation = new CancellationTokenSource();
            _queue.Clear();
        }

        try
        {
            previousCancellation.Cancel();
        }
        catch (ObjectDisposedException)
        {
            // The previous worker may already have completed.
        }

        _logger.LogInformation("ACGNAI 语音队列已清空，并请求停止当前播放。");
    }

    private GSVISpeechSettings LoadSettingsSnapshot()
    {
        var loaded = ConfigureFileHelper.LoadConfig<GSVISpeechSettings>(
            Path.Combine(GlobalConstants.PluginConfigFolder, "Settings.json"));

        return new GSVISpeechSettings
        {
            ApiBaseUrl = loaded.ApiBaseUrl,
            ApiKey = loaded.ApiKey,
            ModelId = loaded.ModelId,
            Voice = loaded.Voice,
            ResponseFormat = loaded.ResponseFormat,
            ExtraParametersJson = loaded.ExtraParametersJson
        };
    }

    private static string GetCachePath(string text, GSVISpeechSettings settings)
    {
        var cacheIdentity = string.Join("\n",
            settings.ApiBaseUrl,
            settings.ModelId,
            settings.Voice,
            settings.ResponseFormat,
            settings.ExtraParametersJson,
            text);

        var hash = Convert.ToHexString(
            SHA256.HashData(Encoding.UTF8.GetBytes(cacheIdentity)));

        var extension = settings.ResponseFormat.Equals(
            "mp3", StringComparison.OrdinalIgnoreCase) ? "mp3" : "wav";

        Directory.CreateDirectory(CacheFolderPath);
        return Path.Combine(CacheFolderPath, $"{hash}.{extension}");
    }

    private async Task ProcessQueueAsync(CancellationToken cancellationToken)
    {
        try
        {
            while (!cancellationToken.IsCancellationRequested)
            {
                SpeechQueueItem? item;

                lock (_queueLock)
                {
                    if (_queue.Count == 0)
                        break;

                    item = _queue.Dequeue();
                }

                cancellationToken.ThrowIfCancellationRequested();
                await ProcessItemAsync(item, cancellationToken);
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            _logger.LogDebug("ACGNAI 语音队列处理已取消。");
        }
        catch (Exception exception)
        {
            _logger.LogError(exception, "处理 ACGNAI 语音队列时发生未处理异常。");
        }
        finally
        {
            bool restartWorker = false;
            CancellationToken nextToken = default;

            lock (_queueLock)
            {
                _workerRunning = false;

                // A new queue may have been populated after ClearSpeechQueue replaced
                // the cancellation source while this worker was shutting down.
                if (_queue.Count > 0 && !_queueCancellation.IsCancellationRequested)
                {
                    _workerRunning = true;
                    restartWorker = true;
                    nextToken = _queueCancellation.Token;
                }
            }

            if (restartWorker)
                _ = ProcessQueueAsync(nextToken);
        }
    }

    private async Task ProcessItemAsync(
        SpeechQueueItem item,
        CancellationToken cancellationToken)
    {
        var cachePath = GetCachePath(item.Text, item.Settings);

        if (!File.Exists(cachePath) || new FileInfo(cachePath).Length == 0)
        {
            _logger.LogDebug("开始请求 ACGNAI 合成语音，模型：{ModelId}", item.Settings.ModelId);

            await AcgnaiApiClient.SynthesizeToFileAsync(
                item.Settings.ApiBaseUrl,
                item.Settings.ApiKey,
                item.Settings.ModelId,
                item.Settings.Voice,
                item.Text,
                item.Settings.ResponseFormat,
                item.Settings.ExtraParametersJson,
                cachePath,
                cancellationToken);
        }
        else
        {
            _logger.LogDebug("命中 ACGNAI 本地语音缓存：{CachePath}", cachePath);
        }

        cancellationToken.ThrowIfCancellationRequested();

        await using var audioStream = new FileStream(
            cachePath, FileMode.Open, FileAccess.Read, FileShare.Read,
            bufferSize: 81920, useAsync: true);

        var volume = (float)(ISpeechService.GlobalSettings?.SpeechVolume ?? 1.0);
        _logger.LogDebug("开始播放 ACGNAI 语音，文本长度：{Length}", item.Text.Length);

        await _audioService.PlayAudioAsync(audioStream, volume, cancellationToken);

        _logger.LogDebug("ACGNAI 语音播放完成。");
    }

    private sealed record SpeechQueueItem(string Text, GSVISpeechSettings Settings);
}
