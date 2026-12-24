using System;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Threading;
using System.Windows;
using GeminiPets.Models;
using GeminiPets.Services;

namespace GeminiPets
{
    public partial class App : Application
    {
        private Mutex? _singleInstanceMutex;

        [DllImport("kernel32.dll")]
        private static extern bool AttachConsole(int dwProcessId);

        [DllImport("kernel32.dll")]
        private static extern bool AllocConsole();

        private const int ATTACH_PARENT_PROCESS = -1;

        protected override void OnStartup(StartupEventArgs e)
        {
            base.OnStartup(e);
            AppPaths.EnsureDirectories();
            WriteRepoPathPointer();

            bool isGenerateAssets = e.Args.Any(a => string.Equals(a, "--generate-assets", StringComparison.OrdinalIgnoreCase));
            bool isSelfTest = e.Args.Any(a => string.Equals(a, "--self-test", StringComparison.OrdinalIgnoreCase));
            bool forceRegen = e.Args.Any(a => string.Equals(a, "--force-assets", StringComparison.OrdinalIgnoreCase));

            if (isGenerateAssets || isSelfTest)
            {
                AttachConsole(ATTACH_PARENT_PROCESS);
                try
                {
                    DefaultPetsGenerator.EnsureDefaultPets(AppPaths.PetsDir, forceRegenerate: forceRegen);
                    if (isSelfTest)
                    {
                        RunSelfTest();
                    }
                    else
                    {
                        Console.WriteLine("ASSETS_GENERATED");
                    }
                    Shutdown(0);
                }
                catch (Exception ex)
                {
                    Console.Error.WriteLine("SELF_TEST_FAILED: " + ex);
                    Shutdown(1);
                }
                return;
            }

            // Ensure default pets exist on normal startup
            DefaultPetsGenerator.EnsureDefaultPets(AppPaths.PetsDir, forceRegenerate: false);

            bool createdNew;
            _singleInstanceMutex = new Mutex(true, @"Local\GeminiPets_Antigravity_Overlay", out createdNew);
            if (!createdNew)
            {
                // Already running: wake existing Cletus instead of spawning a second pug
                try
                {
                    var wakeCmd = new PetCommand
                    {
                        Id = Guid.NewGuid().ToString("N"),
                        Action = "wake",
                        Message = "I'm already right here! *snort*"
                    };
                    PetJson.WriteAtomic(AppPaths.PetCommandFile, JsonSerializer.Serialize(wakeCmd, PetJson.WriteOptions));
                }
                catch
                {
                }
                Shutdown(0);
                return;
            }

            var mainWindow = new MainWindow();
            MainWindow = mainWindow;
            mainWindow.Show();
        }

        private static void WriteRepoPathPointer()
        {
            try
            {
                string geminiDir = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
                    ".gemini");
                Directory.CreateDirectory(geminiDir);
                string pointerPath = Path.Combine(geminiDir, "gemini-pets-path.txt");
                PetJson.WriteAtomic(pointerPath, AppPaths.BaseDir.Trim());
            }
            catch
            {
            }
        }

        private static void RunSelfTest()
        {
            string[] expectedPets = { "cletus", "gemini-spark" };
            string[] expectedStates = { "idle", "thinking", "working", "waiting", "ready", "error" };

            foreach (string petId in expectedPets)
            {
                LoadedPet? loaded = PetBundleLoader.LoadPet(AppPaths.PetsDir, petId);
                if (loaded == null)
                {
                    throw new InvalidOperationException($"Failed to load pet bundle: {petId}");
                }

                foreach (string st in expectedStates)
                {
                    if (!loaded.Animations.TryGetValue(st, out var frames) || frames.Length != 4)
                    {
                        throw new InvalidOperationException($"Pet '{petId}' animation '{st}' expected 4 frames.");
                    }

                    foreach (var frame in frames)
                    {
                        if (frame == null || frame.PixelWidth != 32 || frame.PixelHeight != 32)
                        {
                            throw new InvalidOperationException($"Pet '{petId}' animation '{st}' has invalid frame dimensions.");
                        }
                    }
                }
            }

            // Round-trip PetLiveState JSON
            var sample = new PetLiveState
            {
                State = "working",
                Detail = "Writing code",
                Tool = "edit_file",
                ConversationId = "self-test",
                UpdatedAt = DateTime.UtcNow.ToString("O")
            };
            string json = JsonSerializer.Serialize(sample, PetJson.WriteOptions);
            var parsed = JsonSerializer.Deserialize<PetLiveState>(json, PetJson.ReadOptions);
            if (parsed == null || parsed.State != "working" || parsed.Tool != "edit_file")
            {
                throw new InvalidOperationException("PetLiveState JSON round-trip failed.");
            }

            Console.WriteLine("SELF_TEST_OK");
        }

        protected override void OnExit(ExitEventArgs e)
        {
            try
            {
                _singleInstanceMutex?.ReleaseMutex();
                _singleInstanceMutex?.Dispose();
            }
            catch
            {
            }
            base.OnExit(e);
        }
    }
}
