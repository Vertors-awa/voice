using CommunityToolkit.Mvvm.ComponentModel;

namespace GSVIsland.Models;

/// <summary>
/// ACGNAI OpenAI-compatible TTS settings.
/// </summary>
public class GSVISpeechSettings : ObservableRecipient
{
    private string _apiBaseUrl = "https://www.acgnai.top/tts/v1";
    private string _apiKey = "";
    private string _modelId = "gsv";
    private string _voice = "";
    private string _responseFormat = "wav";
    private string _extraParametersJson = "";

    public string ApiBaseUrl
    {
        get => _apiBaseUrl;
        set
        {
            if (value == _apiBaseUrl) return;
            _apiBaseUrl = value;
            OnPropertyChanged();
        }
    }

    public string ApiKey
    {
        get => _apiKey;
        set
        {
            if (value == _apiKey) return;
            _apiKey = value;
            OnPropertyChanged();
        }
    }

    public string ModelId
    {
        get => _modelId;
        set
        {
            if (value == _modelId) return;
            _modelId = value;
            OnPropertyChanged();
        }
    }

    public string Voice
    {
        get => _voice;
        set
        {
            if (value == _voice) return;
            _voice = value;
            OnPropertyChanged();
        }
    }

    public string ResponseFormat
    {
        get => _responseFormat;
        set
        {
            if (value == _responseFormat) return;
            _responseFormat = value;
            OnPropertyChanged();
        }
    }

    /// <summary>
    /// Direct HTTP extension fields. The properties are merged into the top-level
    /// JSON request body as required by the ACGNAI HTTP API.
    /// </summary>
    public string ExtraParametersJson
    {
        get => _extraParametersJson;
        set
        {
            if (value == _extraParametersJson) return;
            _extraParametersJson = value;
            OnPropertyChanged();
        }
    }
}
