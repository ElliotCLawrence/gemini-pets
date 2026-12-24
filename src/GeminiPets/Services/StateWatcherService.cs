using System;
using System.IO;
using System.Text.Json;
using System.Windows.Threading;
using GeminiPets.Models;

namespace GeminiPets.Services
{
    public sealed class StateWatcherService : IDisposable
    {
        private readonly string _stateFile;
        private readonly string _commandFile;
        private readonly Dispatcher _dispatcher;
        private readonly DispatcherTimer _pollTimer;
        private FileSystemWatcher? _fsw;

        private DateTime _lastStateWriteUtc = DateTime.MinValue;
        private string _lastStateRaw = string.Empty;
        private DateTime _lastCommandWriteUtc = DateTime.MinValue;
        private string _lastCommandId = string.Empty;
        private DateTime _activeWorkStartedUtc = DateTime.MinValue;
        private string _currentTrackedState = "idle";

        public event Action<PetLiveState>? StateChanged;
        public event Action<PetCommand>? CommandReceived;

        public StateWatcherService(string stateDir, Dispatcher dispatcher)
        {
            Directory.CreateDirectory(stateDir);
            _stateFile = Path.Combine(stateDir, "pet_state.json");
            _commandFile = Path.Combine(stateDir, "pet_command.json");
            _dispatcher = dispatcher;

            _pollTimer = new DispatcherTimer(DispatcherPriority.Background, _dispatcher)
            {
                Interval = TimeSpan.FromMilliseconds(300)
            };
            _pollTimer.Tick += (_, _) => CheckFiles();

            // Record any pre-existing command ID so we don't replay stale commands on startup
            TrySeedInitialCommand();
            StartWatcher(stateDir);
            _pollTimer.Start();
            CheckFiles();
        }

        private void TrySeedInitialCommand()
        {
            try
            {
                if (!File.Exists(_commandFile)) return;
                _lastCommandWriteUtc = File.GetLastWriteTimeUtc(_commandFile);
                string raw = ReadSharedText(_commandFile);
                var cmd = JsonSerializer.Deserialize<PetCommand>(raw, PetJson.ReadOptions);
                if (cmd != null && !string.IsNullOrEmpty(cmd.Id))
                {
                    _lastCommandId = cmd.Id;
                }
            }
            catch
            {
            }
        }

        private void StartWatcher(string stateDir)
        {
            try
            {
                _fsw = new FileSystemWatcher(stateDir, "*.json")
                {
                    NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.FileName | NotifyFilters.CreationTime | NotifyFilters.Size,
                    EnableRaisingEvents = true
                };
                _fsw.Changed += (_, _) => _dispatcher.BeginInvoke(CheckFiles);
                _fsw.Created += (_, _) => _dispatcher.BeginInvoke(CheckFiles);
                _fsw.Renamed += (_, _) => _dispatcher.BeginInvoke(CheckFiles);
            }
            catch
            {
            }
        }

        private void CheckFiles()
        {
            CheckStateFile();
            CheckCommandFile();

            // Relax stale thinking/working state back to idle after 10 minutes
            if ((_currentTrackedState == "thinking" || _currentTrackedState == "working") &&
                _activeWorkStartedUtc != DateTime.MinValue &&
                (DateTime.UtcNow - _activeWorkStartedUtc) > TimeSpan.FromMinutes(10))
            {
                _currentTrackedState = "idle";
                _activeWorkStartedUtc = DateTime.MinValue;
                StateChanged?.Invoke(new PetLiveState
                {
                    State = "idle",
                    Detail = "*snort* resting again"
                });
            }
        }

        private void CheckStateFile()
        {
            try
            {
                if (!File.Exists(_stateFile)) return;
                DateTime writeUtc = File.GetLastWriteTimeUtc(_stateFile);
                if (writeUtc == _lastStateWriteUtc) return;

                string raw = ReadSharedText(_stateFile);
                if (string.IsNullOrWhiteSpace(raw) || raw == _lastStateRaw)
                {
                    _lastStateWriteUtc = writeUtc;
                    return;
                }

                var state = JsonSerializer.Deserialize<PetLiveState>(raw, PetJson.ReadOptions);
                if (state == null) return;

                _lastStateWriteUtc = writeUtc;
                _lastStateRaw = raw;

                string normalized = (state.State ?? "idle").Trim().ToLowerInvariant();
                state.State = normalized;
                _currentTrackedState = normalized;
                if (normalized == "thinking" || normalized == "working")
                {
                    _activeWorkStartedUtc = DateTime.UtcNow;
                }
                else
                {
                    _activeWorkStartedUtc = DateTime.MinValue;
                }

                StateChanged?.Invoke(state);
            }
            catch
            {
            }
        }

        private void CheckCommandFile()
        {
            try
            {
                if (!File.Exists(_commandFile)) return;
                DateTime writeUtc = File.GetLastWriteTimeUtc(_commandFile);
                if (writeUtc == _lastCommandWriteUtc) return;

                string raw = ReadSharedText(_commandFile);
                if (string.IsNullOrWhiteSpace(raw)) return;

                var cmd = JsonSerializer.Deserialize<PetCommand>(raw, PetJson.ReadOptions);
                if (cmd == null || string.IsNullOrWhiteSpace(cmd.Action)) return;

                string effectiveId = !string.IsNullOrWhiteSpace(cmd.Id) ? cmd.Id : writeUtc.Ticks.ToString();
                if (effectiveId == _lastCommandId)
                {
                    _lastCommandWriteUtc = writeUtc;
                    return;
                }

                _lastCommandWriteUtc = writeUtc;
                _lastCommandId = effectiveId;
                CommandReceived?.Invoke(cmd);
            }
            catch
            {
            }
        }

        private static string ReadSharedText(string path)
        {
            using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var sr = new StreamReader(fs);
            return sr.ReadToEnd();
        }

        public void Dispose()
        {
            _pollTimer.Stop();
            if (_fsw != null)
            {
                _fsw.EnableRaisingEvents = false;
                _fsw.Dispose();
                _fsw = null;
            }
        }
    }
}
