using Avalonia.Interactivity;
using ClassIsland.Core.Abstractions.Controls;
using ClassIsland.Shared.Helpers;
using GSVIsland.Models;
using GSVIsland.Services;
using GSVIsland.Shared;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Runtime.CompilerServices;

namespace GSVIsland.Controls.SpeechProviderSettingsControls;

/// <summary>
/// ACGNAI TTS provider settings.
/// </summary>
public partial class GSVISpeechServiceSettingsControl : SpeechProviderControlBase, INotifyPropertyChanged
{
    private TtsModelOption? _selectedModel;
    private bool _isBusy;
    private string _statusMessage = "请填写 API Key，然后获取模型列表。";
    private event PropertyChangedEventHandler? _propertyChanged;

    public GSVISpeechSettings Settings { get; private set; } = new();
    public ObservableCollection<TtsModelOption> AvailableModels { get; } = new();

    public TtsModelOption? SelectedModel
    {
        get => _selectedModel;
        set
        {
            if (ReferenceEquals(_selectedModel, value))
                return;
            _selectedModel = value;
            if (value != null)
                Settings.ModelId = value.Id;
            OnPropertyChanged();
        }
    }

    public bool IsBusy
    {
        get => _isBusy;
        private set
        {
            if (_isBusy == value) return;
            _isBusy = value;
            OnPropertyChanged();
        }
    }

    public string StatusMessage
    {
        get => _statusMessage;
        private set
        {
            if (_statusMessage == value) return;
            _statusMessage = value;
            OnPropertyChanged();
        }
    }

    public GSVISpeechServiceSettingsControl()
    {
        InitializeComponent();
        LoadSettings();
    }

    private void LoadSettings()
    {
        Settings = ConfigureFileHelper.LoadConfig<GSVISpeechSettings>(
            Path.Combine(GlobalConstants.PluginConfigFolder, "Settings.json"));

        Settings.PropertyChanged += (_, _) =>
        {
            ConfigureFileHelper.SaveConfig<GSVISpeechSettings>(
                Path.Combine(GlobalConstants.PluginConfigFolder, "Settings.json"), Settings);
        };

        DataContext = this;
    }

    private async void RefreshModels_OnClick(object? sender, RoutedEventArgs e)
    {
        if (IsBusy)
            return;

        try
        {
            IsBusy = true;
            StatusMessage = "正在连接 ACGNAI 并读取可用 TTS 模型…";

            var models = await AcgnaiApiClient.GetModelsAsync(
                Settings.ApiBaseUrl, Settings.ApiKey);

            AvailableModels.Clear();
            foreach (var model in models)
                AvailableModels.Add(model);

            if (models.Count == 0)
            {
                SelectedModel = null;
                StatusMessage = "请求成功，但当前账号没有返回可用模型。";
                return;
            }

            SelectedModel = models.FirstOrDefault(
                model => string.Equals(model.Id, Settings.ModelId, StringComparison.Ordinal))
                ?? models[0];

            StatusMessage = $"获取成功，共 {models.Count} 个模型。当前模型：{SelectedModel.Id}";
        }
        catch (Exception exception)
        {
            StatusMessage = $"获取模型列表失败：{exception.Message}";
        }
        finally
        {
            IsBusy = false;
        }
    }

    event PropertyChangedEventHandler? INotifyPropertyChanged.PropertyChanged
    {
        add => _propertyChanged += value;
        remove => _propertyChanged -= value;
    }

    private void OnPropertyChanged([CallerMemberName] string? propertyName = null)
    {
        _propertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
    }
}
