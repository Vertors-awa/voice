using ClassIsland.Core;
using ClassIsland.Core.Abstractions.Services.SpeechService;
using ClassIsland.Core.Attributes;
using ClassIsland.Shared.Helpers;
using GSVIsland.Models;
using GSVIsland.Services;
using GSVIsland.Shared;
using Microsoft.Extensions.Logging;
using SoundFlow;
using SoundFlow.Components;
using SoundFlow.Providers;
using System.Security.Cryptography;
using System.Text;
using ClassIsland.Core.Abstractions.Services;

namespace GSVIsland.Services.SpeechService;

[SpeechProviderInfo("classisland.speech.GSVI", "ACGNAI TTS")]
public class GSVIService : ISpeechService
{
    public static readonly string GSVICacheFolderPath =
        Path.Combine(GlobalConstants.PluginConfigFolder, "ACGNAICache");

    private readonly ILogger<GSVIService> Logger;
    private readonly AudioEngine audioEngine;
    private readonly IAudioService AudioService;

    private GSVISpeechSettings Settings { get; set; } = new();
    private Queue<GSVIPlayInfo> PlayingQueue { get; } = new();
    private bool IsPlaying { get; set; }
    private CancellationTokenSource? requestingCancellationTokenSource;
    private SoundPlayer? CurrentSoundPlayer { get; set; }

    public GSVIService(ILogger<GSVIService> logger, IAudioService audioService)
    {
        audioEngine = audioService.AudioEngine;
        AudioService = audioService;
        Logger = logger;
        ReloadConfig();
        Logger.LogInformation("ACGNAI TTS 服务已初始化。");
    }

    public void ReloadConfig()
    {
        Settings = ConfigureFileHelper.LoadConfig<GSVISpeechSettings>(
            Path.Combine(GlobalConstants.PluginConfigFolder, "Settings.json"));
    }

    private string GetCachePath(string text, GSVISpeechSettings settings)
    {
        var cacheIdentity = string.Join("\n",
            settings.ModelId, settings.Voice, settings.ResponseFormat, settings.ExtraParametersJson, text);
        var hash = Convert.ToHexString(MD5.HashData(Encoding.UTF8.GetBytes(cacheIdentity)));
        var extension = settings.ResponseFormat.Equals("mp3", StringComparison.OrdinalIgnoreCase)
            ? "mp3"
            : "wav";
        Directory.CreateDirectory(GSVICacheFolderPath);
        return Path.Combine(GSVICacheFolderPath, $"{hash}.{extension}");
    }

    public void EnqueueSpeechQueue(string text)
    {
        ReloadConfig();
        var settings = Settings;

        if (string.IsNullOrWhiteSpace(text))
            return;

        if (text.Length > 4096)
        {
            Logger.LogWarning("文本长度超过 ACGNAI 单次合成上限，已跳过。");
            return;
        }

        Logger.LogInformation("使用 ACGNAI 模型 {ModelId}、音色 {Voice} 朗读文本：{Text}",
            settings.ModelId, settings.Voice, text);

        var previousCts = requestingCancellationTokenSource;
        requestingCancellationTokenSource = new CancellationTokenSource();
        if (previousCts is { IsCancellationRequested: false })
        {
            requestingCancellationTokenSource =
                CancellationTokenSource.CreateLinkedTokenSource(previousCts.Token,
                    requestingCancellationTokenSource.Token);
        }

        var cache = GetCachePath(text, settings);
        Logger.LogDebug("语音缓存路径：{CachePath}", cache);

        Task<bool>? task = null;
        if (!File.Exists(cache))
            task = GenerateSpeechAsync(text, cache, settings, requestingCancellationTokenSource.Token);

        if (requestingCancellationTokenSource.IsCancellationRequested)
            return;

        PlayingQueue.Enqueue(new GSVIPlayInfo(cache, new CancellationTokenSource(), task));
        _ = ProcessPlayerList();
    }

    public void ClearSpeechQueue()
    {
        requestingCancellationTokenSource?.Cancel();
        try
        {
            CurrentSoundPlayer?.Stop();
            CurrentSoundPlayer?.Dispose();
            CurrentSoundPlayer = null;
        }
        catch (Exception exception)
        {
            Logger.LogDebug(exception, "停止当前语音播放时发生异常。");
        }

        while (PlayingQueue.Count > 0)
        {
            var playInfo = PlayingQueue.Dequeue();
            playInfo.CancellationTokenSource.Cancel();
        }
    }

    private async Task<bool> GenerateSpeechAsync(
        string text,
        string filePath,
        GSVISpeechSettings settings,
        CancellationToken cancellationToken)
    {
        try
        {
            await AcgnaiApiClient.SynthesizeToFileAsync(
                settings.ApiBaseUrl,
                settings.ApiKey,
                settings.ModelId,
                settings.Voice,
                text,
                settings.ResponseFormat,
                settings.ExtraParametersJson,
                filePath,
                cancellationToken);

            Logger.LogDebug("ACGNAI 语音已生成并保存到：{FilePath}", filePath);
            return true;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            Logger.LogDebug("ACGNAI 语音合成请求已取消。");
            return false;
        }
        catch (Exception exception)
        {
            Logger.LogError(exception, "ACGNAI 语音合成失败。");
            return false;
        }
    }

    private async Task ProcessPlayerList()
    {
        if (IsPlaying)
            return;
        IsPlaying = true;

        while (PlayingQueue.Count > 0)
        {
            var playInfo = PlayingQueue.Dequeue();
            if (playInfo.CancellationTokenSource.IsCancellationRequested)
                continue;

            if (playInfo.DownloadTask != null)
            {
                Logger.LogDebug("等待 ACGNAI 语音生成完成...");
                var result = await playInfo.DownloadTask;
                if (!result)
                {
                    Logger.LogError("语音生成失败：{FilePath}", playInfo.FilePath);
                    continue;
                }
                Logger.LogDebug("语音生成完成。");
            }

            if (!File.Exists(playInfo.FilePath))
            {
                Logger.LogError("语音文件不存在：{FilePath}", playInfo.FilePath);
                continue;
            }

            CurrentSoundPlayer?.Stop();
            CurrentSoundPlayer?.Dispose();
            using var device = AudioService.TryInitializeDefaultPlaybackDevice();
            device?.Start();

            try
            {
                Stream stream = File.OpenRead(playInfo.FilePath);
                var provider = new StreamDataProvider(
                    audioEngine, IAudioService.DefaultAudioFormat, stream);
                var player = new SoundPlayer(
                    audioEngine, IAudioService.DefaultAudioFormat, provider)
                {
                    Volume = (float)ISpeechService.GlobalSettings.SpeechVolume
                };

                CurrentSoundPlayer = player;
                Logger.LogDebug("开始播放 {FilePath}", playInfo.FilePath);
                device?.MasterMixer.AddComponent(player);

                var playbackTcs = new TaskCompletionSource<bool>(
                    TaskCreationOptions.RunContinuationsAsynchronously);

                void PlaybackStoppedHandler(object? sender, EventArgs args)
                {
                    playInfo.IsPlayingCompleted = true;
                    playbackTcs.TrySetResult(true);
                }

                player.PlaybackEnded += PlaybackStoppedHandler;
                player.Play();
                playInfo.IsPlayingCompleted = false;

                await playbackTcs.Task;

                player.PlaybackEnded -= PlaybackStoppedHandler;
                Logger.LogDebug("结束播放 {FilePath}", playInfo.FilePath);
            }
            catch (Exception exception)
            {
                Logger.LogError(exception, "无法播放语音。");
            }
        }

        CurrentSoundPlayer = null;
        IsPlaying = false;
    }
}

public sealed class GSVIPlayInfo
{
    public GSVIPlayInfo(
        string filePath,
        CancellationTokenSource cancellationTokenSource,
        Task<bool>? downloadTask = null)
    {
        FilePath = filePath;
        CancellationTokenSource = cancellationTokenSource;
        DownloadTask = downloadTask;
    }

    public string FilePath { get; }
    public CancellationTokenSource CancellationTokenSource { get; }
    public Task<bool>? DownloadTask { get; }
    public bool IsPlayingCompleted { get; set; }
}
