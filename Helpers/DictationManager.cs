using System.IO;
using System.Net.Http;
using System.Text.Json;
using ICSharpCode.SharpZipLib.BZip2;
using ICSharpCode.SharpZipLib.Tar;
using NAudio.Wave;
using SherpaOnnx;

namespace MultiAI.Helpers;

public enum DictationState
{
    /// <summary>No dictation in progress.</summary>
    Idle,
    /// <summary>Model downloading or loading into memory (first use / after a switch).</summary>
    Preparing,
    /// <summary>Microphone capture active.</summary>
    Recording,
    /// <summary>Audio captured, transcription running.</summary>
    Transcribing
}

/// <summary>A downloadable local speech-recognition model.</summary>
public sealed record DictationModel(
    string Id,
    string DisplayName,
    string Description,
    string TarballUrl,
    /// <summary>Top-level folder inside the tarball (also the on-disk folder name).</summary>
    string FolderName,
    long TarballBytes)
{
    public override string ToString() => DisplayName;
}

/// <summary>
/// Push-to-dictate engine: captures microphone audio (NAudio), transcribes it
/// locally with a sherpa-onnx Parakeet model, and hands the text back via
/// <see cref="DictationReady"/>. The UI (MainWindow) decides where the text goes.
///
/// Models ship as tar.bz2 on the sherpa-onnx GitHub releases and are unpacked
/// once under %LOCALAPPDATA%\MultiAI\asr\; the chosen model id persists in
/// dictation.json next to the app's other settings. Everything runs offline.
///
/// Threading: public methods are called from the UI thread. DataAvailable
/// arrives on NAudio's recording thread (only the lock-guarded sample buffer is
/// touched there); RecordingStopped is posted to the UI SynchronizationContext;
/// the remaining events may fire from worker threads — subscribers must marshal
/// to the dispatcher regardless.
/// </summary>
public static class DictationManager
{
    // ——— Models ———

    public static readonly DictationModel ModelV3 = new(
        "v3",
        "Parakeet TDT 0.6B v3",
        "Multilingual: English + 24 European languages, auto-detected. " +
        "Slightly weaker English than v2.",
        "https://github.com/k2-fsa/sherpa-onnx/releases/download/asr-models/sherpa-onnx-nemo-parakeet-tdt-0.6b-v3-int8.tar.bz2",
        "sherpa-onnx-nemo-parakeet-tdt-0.6b-v3-int8",
        487_211_443);

    public static readonly DictationModel ModelV2 = new(
        "v2",
        "Parakeet TDT 0.6B v2",
        "English only, but the most accurate English of the Parakeet models.",
        "https://github.com/k2-fsa/sherpa-onnx/releases/download/asr-models/sherpa-onnx-nemo-parakeet-tdt-0.6b-v2-int8.tar.bz2",
        "sherpa-onnx-nemo-parakeet-tdt-0.6b-v2-int8",
        482_440_461);

    public static readonly IReadOnlyList<DictationModel> Models = new[] { ModelV3, ModelV2 };

    // ——— State ———

    public static DictationState State { get; private set; } = DictationState.Idle;

    /// <summary>Human-readable detail for the current state (download %, chunk progress, …).</summary>
    public static string? StatusDetail { get; private set; }

    /// <summary>Raised on any state or detail change (possibly from a worker thread).</summary>
    public static event Action? StateChanged;

    /// <summary>Raised with the recognized text when transcription succeeds.</summary>
    public static event Action<string>? DictationReady;

    /// <summary>Raised with a user-facing message when dictation cannot produce text.</summary>
    public static event Action<string>? DictationFailed;

    /// <summary>Raised when an active recording was cancelled and its audio discarded.</summary>
    public static event Action? DictationCancelled;

    // Generous enough for a 460 MB model on a slow link; a truly stuck
    // connection is still recoverable through Cancel().
    private static readonly HttpClient _http = new() { Timeout = TimeSpan.FromMinutes(120) };
    private static readonly object _recognizerLock = new();
    private static readonly object _bufferLock = new();

    private static OfflineRecognizer? _recognizer;
    private static string? _loadedModelId;
    private static Task? _prepareTask;
    private static CancellationTokenSource? _prepareCts;
    private static CancellationTokenSource? _transcribeCts;
    private static WaveIn? _waveIn;
    private static List<float> _samples = new();
    private static bool _settingsLoaded;
    private static DictationModel? _selectedModel;

    // ——— Settings persistence ———

    private static readonly string SettingsPath = Path.Combine(
        AppSettings.ConfigDirectory, "dictation.json");

    private static readonly string ModelsRoot = Path.Combine(
        AppSettings.ConfigDirectory, "asr");

    /// <summary>
    /// The model dictation uses. Lazily loaded from dictation.json (the
    /// PathManager pattern) so the persisted choice survives app restarts.
    /// </summary>
    public static DictationModel? SelectedModel
    {
        get
        {
            if (!_settingsLoaded) LoadSettings();
            return _selectedModel;
        }
    }

    /// <summary>True once the user has picked a model (first 🎤 click shows the chooser otherwise).</summary>
    public static bool HasChosenModel
    {
        get
        {
            if (!_settingsLoaded) LoadSettings();
            return _selectedModel != null;
        }
    }

    /// <summary>Persists the model choice; called by the chooser dialog.</summary>
    public static void SelectModel(DictationModel model)
    {
        if (!_settingsLoaded) LoadSettings();
        _selectedModel = model;
        SaveSettings();
    }

    private static void LoadSettings()
    {
        _settingsLoaded = true;
        try
        {
            if (!File.Exists(SettingsPath)) return;
            var json = JsonSerializer.Deserialize<JsonElement>(File.ReadAllText(SettingsPath));
            string? id = json.TryGetProperty("modelId", out var el) && el.ValueKind == JsonValueKind.String
                ? el.GetString() : null;
            _selectedModel = Models.FirstOrDefault(m => m.Id == id);
        }
        catch
        {
            // Corrupt settings fall back to the chooser dialog.
            _selectedModel = null;
        }
    }

    private static void SaveSettings()
    {
        if (AppSettings.SuppressConfigWrites) return;

        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(SettingsPath)!);
            File.WriteAllText(SettingsPath, JsonSerializer.Serialize(
                new { modelId = SelectedModel?.Id },
                new JsonSerializerOptions { WriteIndented = true }));
        }
        catch { /* best effort */ }
    }

    // ——— Model installation ———

    public static string GetModelDir(DictationModel model) => Path.Combine(ModelsRoot, model.FolderName);

    public static bool IsModelInstalled(DictationModel model)
    {
        string dir = GetModelDir(model);
        return File.Exists(Path.Combine(dir, "tokens.txt")) &&
               File.Exists(Path.Combine(dir, "encoder.int8.onnx")) &&
               File.Exists(Path.Combine(dir, "decoder.int8.onnx")) &&
               File.Exists(Path.Combine(dir, "joiner.int8.onnx"));
    }

    /// <summary>Total size on disk of an installed model, in bytes (0 when absent).</summary>
    public static long GetModelSizeBytes(DictationModel model)
    {
        try
        {
            string dir = GetModelDir(model);
            if (!Directory.Exists(dir)) return 0;
            return Directory.EnumerateFiles(dir, "*", SearchOption.AllDirectories)
                            .Sum(f => new FileInfo(f).Length);
        }
        catch { return 0; }
    }

    /// <summary>
    /// Deletes an installed model's files. Unloads the recognizer first when it
    /// is the model in memory, so the next dictation re-downloads/reloads.
    /// Returns true when the model folder is gone afterwards.
    /// </summary>
    public static bool DeleteModel(DictationModel model)
    {
        if (State != DictationState.Idle)
            throw new InvalidOperationException("A dictation is in progress.");

        lock (_recognizerLock)
        {
            if (_loadedModelId == model.Id)
            {
                _recognizer?.Dispose();
                _recognizer = null;
                _loadedModelId = null;
            }
        }

        try
        {
            string dir = GetModelDir(model);
            if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true);
            return !Directory.Exists(dir);
        }
        catch
        {
            return false;
        }
    }

    /// <summary>
    /// Makes the selected model usable: downloads and unpacks it if needed, then
    /// loads it into the recognizer. Safe to call repeatedly; concurrent callers
    /// share one preparation. Throws on failure so the UI can show the reason.
    /// </summary>
    public static async Task EnsureReadyAsync(DictationModel model)
    {
        if (_loadedModelId == model.Id) return;

        if (_prepareTask is { IsCompleted: false })
        {
            await _prepareTask;
            return;
        }

        _prepareCts?.Dispose();
        _prepareCts = new CancellationTokenSource();
        var token = _prepareCts.Token;
        _prepareTask = Task.Run(() => PrepareAsync(model, token), token);
        try
        {
            await _prepareTask;
        }
        catch (OperationCanceledException)
        {
            SetState(DictationState.Idle, null);
            throw new OperationCanceledException("Model download cancelled.");
        }
    }

    private static async Task PrepareAsync(DictationModel model, CancellationToken token)
    {
        SetState(DictationState.Preparing, IsModelInstalled(model) ? "Loading model…" : "Downloading model…");
        token.ThrowIfCancellationRequested();

        if (!IsModelInstalled(model))
            await DownloadAndExtractAsync(model, token);

        SetState(DictationState.Preparing, "Loading model…");
        try
        {
            LoadRecognizer(model);
        }
        catch
        {
            // A model that installs but loads badly (e.g. a corrupt download —
            // there is no checksum on the archive) must not stay installed:
            // delete it so the next attempt re-downloads instead of failing
            // the same way forever.
            try { Directory.Delete(GetModelDir(model), recursive: true); } catch { }
            throw;
        }

        // The load takes seconds — honor a cancel that landed during it (the
        // OCE flows through EnsureReadyAsync into the click handler's cleanup;
        // without this check the user's cancel would be silently swallowed and
        // a recording would start anyway).
        token.ThrowIfCancellationRequested();

        SetState(DictationState.Idle, null);
    }

    private static async Task DownloadAndExtractAsync(DictationModel model, CancellationToken token)
    {
        Directory.CreateDirectory(ModelsRoot);
        string tarPath = Path.Combine(ModelsRoot, model.FolderName + ".tar.bz2");
        string modelDir = GetModelDir(model);

        try
        {
            // Download with progress reporting (long pause while a 460 MB file
            // arrives would otherwise look like a hang).
            using (var resp = await _http.GetAsync(model.TarballUrl, HttpCompletionOption.ResponseHeadersRead, token))
            {
                resp.EnsureSuccessStatusCode();
                // Trust the response's actual size; the recorded constant is only
                // a fallback in case upstream re-publishes the asset at a new size.
                long total = resp.Content.Headers.ContentLength ?? model.TarballBytes;
                await using var src = await resp.Content.ReadAsStreamAsync(token);
                await using var dst = File.Create(tarPath);
                var buffer = new byte[1024 * 512];
                long received = 0;
                int lastPercent = -1;
                int read;
                while ((read = await src.ReadAsync(buffer, token)) > 0)
                {
                    await dst.WriteAsync(buffer.AsMemory(0, read), token);
                    received += read;
                    if (total > 0)
                    {
                        int percent = (int)(received * 100 / total);
                        if (percent != lastPercent)
                        {
                            lastPercent = percent;
                            SetState(DictationState.Preparing, $"Downloading model… {percent}%");
                        }
                    }
                }
            }

            // Extract. Entries carry a top-level folder (…/{FolderName}/file), and
            // we unpack straight into the asr root so the on-disk layout matches.
            token.ThrowIfCancellationRequested();
            SetState(DictationState.Preparing, "Extracting model…");
            string destRoot = Path.GetFullPath(ModelsRoot);
            await using var file = File.OpenRead(tarPath);
            using var bz = new BZip2InputStream(file);
            using var tar = new TarInputStream(bz, System.Text.Encoding.UTF8);
            while (tar.GetNextEntry() is { } entry)
            {
                if (entry.IsDirectory) continue;
                string rel = entry.Name.Replace('\\', '/').TrimStart('/');
                string destPath = Path.GetFullPath(Path.Combine(destRoot, rel));
                if (!destPath.StartsWith(destRoot + Path.DirectorySeparatorChar, StringComparison.Ordinal))
                    continue; // refuse paths escaping the destination
                Directory.CreateDirectory(Path.GetDirectoryName(destPath)!);
                await using var output = File.Create(destPath);
                tar.CopyEntryContents(output);
            }

            if (!IsModelInstalled(model))
                throw new IOException("Model archive did not contain the expected files.");
        }
        catch
        {
            // Never leave a partial install behind: a failed or cancelled
            // download/extraction must not look like a valid model later.
            try { Directory.Delete(modelDir, recursive: true); } catch { }
            throw;
        }
        finally
        {
            try { File.Delete(tarPath); } catch { }
        }
    }

    private static void LoadRecognizer(DictationModel model)
    {
        lock (_recognizerLock)
        {
            if (_loadedModelId == model.Id && _recognizer != null) return;

            _recognizer?.Dispose();
            _recognizer = null;
            _loadedModelId = null;

            string dir = GetModelDir(model);
            var config = new OfflineRecognizerConfig();
            config.FeatConfig.SampleRate = 16000;
            config.ModelConfig.Tokens = Path.Combine(dir, "tokens.txt");
            config.ModelConfig.Transducer.Encoder = Path.Combine(dir, "encoder.int8.onnx");
            config.ModelConfig.Transducer.Decoder = Path.Combine(dir, "decoder.int8.onnx");
            config.ModelConfig.Transducer.Joiner = Path.Combine(dir, "joiner.int8.onnx");
            config.ModelConfig.NumThreads = 2;
            config.ModelConfig.Debug = 0;

            _recognizer = new OfflineRecognizer(config);
            _loadedModelId = model.Id;
        }
    }

    // ——— Recording ———

    /// <summary>What to do with the buffered audio once the device stops.</summary>
    private enum StopIntent { None, Transcribe, Discard }

    private static StopIntent _stopIntent;

    /// <summary>
    /// Starts microphone capture (16 kHz mono, what the model expects).
    /// Throws when no microphone is available or capture cannot start.
    /// </summary>
    public static void StartRecording()
    {
        if (State != DictationState.Idle) return;
        if (WaveIn.DeviceCount == 0)
            throw new InvalidOperationException("No microphone found.");

        lock (_bufferLock) _samples = new List<float>(16000 * 60);

        _waveIn = new WaveIn
        {
            DeviceNumber = 0,
            WaveFormat = new WaveFormat(16000, 16, 1),
            BufferMilliseconds = 100
        };
        _waveIn.DataAvailable += OnDataAvailable;
        _waveIn.RecordingStopped += OnRecordingStopped;
        try
        {
            _waveIn.StartRecording();
        }
        catch
        {
            // Start can fail (mic in use by another app, device just unplugged):
            // release the capture object so the device isn't left held and the
            // next 🎤 click starts from a clean slate.
            _waveIn.Dispose();
            _waveIn = null;
            lock (_bufferLock) _samples = new List<float>();
            throw;
        }

        SetState(DictationState.Recording, null);
    }

    private static void OnDataAvailable(object? sender, WaveInEventArgs e)
    {
        // 16-bit PCM → float in [-1, 1), the format sherpa-onnx expects.
        // NAudio 3.x delivers this on its dedicated recording thread, not the
        // UI thread — only the lock-guarded buffer may be touched here.
        int count = e.BytesRecorded / 2;
        var chunk = new float[count];
        for (int i = 0; i < count; i++)
            chunk[i] = BitConverter.ToInt16(e.Buffer, i * 2) / 32768f;

        lock (_bufferLock)
        {
            _samples.AddRange(chunk);
        }
    }

    /// <summary>
    /// Stops capture and transcribes in the background; results arrive via
    /// events. The continuation runs in <see cref="HandleRecordingStopped"/>,
    /// not here: NAudio 3.x's StopRecording does not wait — the still-buffered
    /// audio (up to ~300 ms, possibly the last word) is drained by its record
    /// thread afterwards, and RecordingStopped is the signal that the drain is
    /// complete. Snapshotting before that race loses the tail.
    /// </summary>
    public static void StopAndTranscribe()
    {
        if (State != DictationState.Recording || _waveIn == null || _stopIntent != StopIntent.None)
            return;

        _stopIntent = StopIntent.Transcribe;
        try
        {
            _waveIn.StopRecording();
        }
        catch
        {
            // The device is gone and RecordingStopped may never fire — finish
            // the stop here instead (HandleRecordingStopped is idempotent).
            HandleRecordingStopped();
        }
    }

    private static void OnRecordingStopped(object? sender, StoppedEventArgs e)
        => HandleRecordingStopped(e.Exception);

    /// <summary>
    /// Runs once the device is fully stopped and, on the normal path, every
    /// buffered sample has been delivered to DataAvailable (when StopRecording
    /// itself threw the device is already gone and the drain is best-effort).
    /// NAudio 3.x posts RecordingStopped to the SynchronizationContext captured
    /// at construction — the UI dispatcher, since StartRecording runs on the UI
    /// thread. Idempotent: whichever path gets here first (the event, or a catch
    /// around a failed StopRecording) wins; the other becomes a no-op.
    /// </summary>
    private static void HandleRecordingStopped(Exception? exception = null)
    {
        var waveIn = _waveIn;
        var intent = _stopIntent;
        if (waveIn == null && intent == StopIntent.None) return;

        _waveIn = null;
        _stopIntent = StopIntent.None;
        try { waveIn?.Dispose(); } catch { }

        if (intent == StopIntent.Transcribe)
        {
            List<float> snapshot;
            lock (_bufferLock)
            {
                snapshot = _samples;
                _samples = new List<float>();
            }

            if (snapshot.Count < 8000) // under half a second — nothing meaningful to transcribe
            {
                SetState(DictationState.Idle, null);
                DictationFailed?.Invoke("No speech captured.");
                return;
            }

            SetState(DictationState.Transcribing, "Transcribing…");
            _transcribeCts?.Dispose();
            _transcribeCts = new CancellationTokenSource();
            var token = _transcribeCts.Token;
            _ = Task.Run(() => TranscribeAsync(snapshot.ToArray(), token));
            return;
        }

        // Discard (Cancel) or spontaneous stop: drop late-arriving audio too.
        lock (_bufferLock) _samples = new List<float>();

        if (intent == StopIntent.None)
        {
            // Spontaneous stop — e.g. the microphone was unplugged mid-recording
            // and NAudio's record thread bailed on its own. The device is gone
            // but the state machine is still in Recording: release it and
            // surface the reason instead of leaving a dead ⏹ button.
            SetState(DictationState.Idle, null);
            DictationFailed?.Invoke(exception == null
                ? "Microphone stopped unexpectedly."
                : $"Microphone stopped unexpectedly: {exception.Message}");
        }
    }

    /// <summary>
    /// Stops capture and discards the audio (Esc / status-bar link / window
    /// close), cancels an in-flight transcription, or cancels a model download.
    /// Safe in any state; raises <see cref="DictationCancelled"/> when an active
    /// recording or transcription was discarded. Runs on the UI thread.
    /// </summary>
    public static void Cancel()
    {
        try { _prepareCts?.Cancel(); }
        catch (ObjectDisposedException) { }

        bool cancelledSomething = false;

        if (State == DictationState.Recording && _waveIn != null)
        {
            cancelledSomething = true;
            _stopIntent = StopIntent.Discard;
            lock (_bufferLock) _samples = new List<float>();
            try
            {
                _waveIn.StopRecording();
            }
            catch
            {
                // Device gone; finish inline (idempotent with the event).
                HandleRecordingStopped();
            }
        }

        if (State == DictationState.Transcribing && _transcribeCts != null)
        {
            cancelledSomething = true;
            try { _transcribeCts.Cancel(); }
            catch (ObjectDisposedException) { }
        }

        if (State != DictationState.Idle)
            SetState(DictationState.Idle, null);

        if (cancelledSomething)
            DictationCancelled?.Invoke();
    }

    /// <summary>Releases the recognizer (app shutdown). Recording is cancelled first.</summary>
    public static void Shutdown()
    {
        Cancel();
        lock (_recognizerLock)
        {
            _recognizer?.Dispose();
            _recognizer = null;
            _loadedModelId = null;
        }
    }

    // ——— Transcription ———

    private static async Task TranscribeAsync(float[] samples, CancellationToken token)
    {
        try
        {
            NormalizePeak(samples);
            var chunks = SplitIntoChunks(samples, 16000);

            var parts = new List<string>(chunks.Count);
            for (int i = 0; i < chunks.Count; i++)
            {
                // Bail before the per-chunk SetState when a cancel has already
                // landed: re-setting Transcribing after Cancel() went Idle would
                // resurrect the state (the OCE catch below heals any residue of
                // that microsecond window).
                if (token.IsCancellationRequested)
                    return;

                SetState(DictationState.Transcribing,
                    chunks.Count > 1 ? $"Transcribing… part {i + 1}/{chunks.Count}" : "Transcribing…");

                // A chunk already being decoded cannot be aborted safely —
                // cancellation takes effect once it finishes (≤ a few seconds).
                string text = await Task.Run(() => DecodeChunk(chunks[i]), token);
                if (!string.IsNullOrWhiteSpace(text)) parts.Add(text.Trim());
            }

            SetState(DictationState.Idle, null);

            // Cancel() may have fired while the last chunk was decoding: it has
            // already reset the state and raised DictationCancelled, so discard
            // the result silently here.
            if (token.IsCancellationRequested) return;

            string joined = string.Join(" ", parts).Trim();
            if (joined.Length == 0)
                DictationFailed?.Invoke("Nothing recognized — try again.");
            else
                DictationReady?.Invoke(joined);
        }
        catch (OperationCanceledException)
        {
            // Cancel() already reset the state and raised DictationCancelled —
            // but it may have landed between this worker's token check and its
            // per-chunk SetState, briefly resurrecting Transcribing. Heal that.
            if (State == DictationState.Transcribing)
                SetState(DictationState.Idle, null);
        }
        catch (Exception ex)
        {
            SetState(DictationState.Idle, null);
            if (!token.IsCancellationRequested)
                DictationFailed?.Invoke($"Transcription failed: {ex.Message}");
        }
    }

    private static string DecodeChunk(float[] samples)
    {
        lock (_recognizerLock)
        {
            var recognizer = _recognizer ?? throw new InvalidOperationException("Model is not loaded.");
            using var stream = recognizer.CreateStream();
            stream.AcceptWaveform(16000, samples);
            recognizer.Decode(stream);
            return stream.Result.Text ?? string.Empty;
        }
    }

    /// <summary>
    /// Scales the clip so its loudest sample reaches 0.95. The Parakeet frontend
    /// loses very quiet input (sherpa-onnx#4022 family), so quiet microphones
    /// benefit from normalizing before the model sees the audio.
    /// </summary>
    private static void NormalizePeak(float[] samples)
    {
        float peak = 0f;
        foreach (float s in samples)
        {
            float a = Math.Abs(s);
            if (a > peak) peak = a;
        }
        if (peak < 1e-4f) return; // silence — don't amplify noise
        float scale = 0.95f / peak;
        if (scale is > 0.98f and < 1.02f) return; // already healthy
        for (int i = 0; i < samples.Length; i++) samples[i] *= scale;
    }

    /// <summary>
    /// Splits long recordings at silence boundaries into chunks of at most ~15 s.
    /// Whole-clip decoding of long audio degrades badly and grows memory
    /// (measured at 66% WER on a 3-minute clip); the sherpa-onnx guidance for
    /// the Parakeet exports is to split at silences, never at fixed windows.
    /// </summary>
    private static List<float[]> SplitIntoChunks(float[] samples, int sampleRate)
    {
        const int maxChunkSeconds = 15;
        int maxLen = maxChunkSeconds * sampleRate;
        if (samples.Length <= maxLen)
            return new List<float[]> { samples };

        // Frame energies at 50 ms resolution, used to find split points.
        int frame = sampleRate / 20;
        int frames = samples.Length / frame;
        var rms = new double[frames];
        for (int f = 0; f < frames; f++)
        {
            double sum = 0;
            int offset = f * frame;
            for (int i = 0; i < frame; i++)
            {
                float s = samples[offset + i];
                sum += (double)s * s;
            }
            rms[f] = Math.Sqrt(sum / frame);
        }

        var chunks = new List<float[]>();
        int start = 0;
        while (start < samples.Length)
        {
            int remaining = samples.Length - start;
            if (remaining <= maxLen)
            {
                chunks.Add(samples[start..]);
                break;
            }

            // Aim to cut at maxChunkSeconds, but slide up to ±1.5 s around the
            // target to land on the quietest frame (a natural pause) instead.
            int target = start + maxLen;
            int window = sampleRate * 3 / 2;
            int lo = Math.Max(start + 2 * sampleRate, target - window);
            int hi = Math.Min(samples.Length, target + window);
            int bestFrame = target / frame;
            double best = double.MaxValue;
            for (int f = lo / frame; f <= (hi - 1) / frame && f < frames; f++)
            {
                if (rms[f] < best)
                {
                    best = rms[f];
                    bestFrame = f;
                }
            }

            int cut = Math.Clamp(bestFrame * frame + frame / 2, start + 1, samples.Length - 1);
            chunks.Add(samples[start..cut]);
            start = cut;
        }
        return chunks;
    }

    private static void SetState(DictationState state, string? detail)
    {
        State = state;
        StatusDetail = detail;
        StateChanged?.Invoke();
    }
}
