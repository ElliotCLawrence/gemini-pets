using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace GeminiPets.Models
{
    public static class AppPaths
    {
        public static string BaseDir { get; } = ResolveBaseDir();
        public static string PetsDir => Path.Combine(BaseDir, "pets");
        public static string StateDir => Path.Combine(BaseDir, "state");
        public static string SettingsFile => Path.Combine(StateDir, "settings.json");
        public static string PetStateFile => Path.Combine(StateDir, "pet_state.json");
        public static string PetCommandFile => Path.Combine(StateDir, "pet_command.json");

        private static string ResolveBaseDir()
        {
            var dir = new DirectoryInfo(AppContext.BaseDirectory);
            for (int i = 0; i < 6 && dir != null; i++)
            {
                if (Directory.Exists(Path.Combine(dir.FullName, "src", "GeminiPets")) ||
                    File.Exists(Path.Combine(dir.FullName, "Start-GeminiPet.cmd")) ||
                    Directory.Exists(Path.Combine(dir.FullName, "pets")))
                {
                    return dir.FullName;
                }
                dir = dir.Parent;
            }

            // Standalone exe downloaded outside the repo (e.g. Desktop/Downloads): keep data tidy in LocalAppData
            return Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "GeminiPets");
        }

        public static void EnsureDirectories()
        {
            Directory.CreateDirectory(PetsDir);
            Directory.CreateDirectory(StateDir);
        }
    }

    public static class PetJson
    {
        public static readonly JsonSerializerOptions ReadOptions = new JsonSerializerOptions
        {
            PropertyNameCaseInsensitive = true,
            ReadCommentHandling = JsonCommentHandling.Skip,
            AllowTrailingCommas = true
        };

        public static readonly JsonSerializerOptions WriteOptions = new JsonSerializerOptions
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            WriteIndented = true,
            DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
        };

        public static void WriteAtomic(string path, string content)
        {
            string? dir = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(dir))
            {
                Directory.CreateDirectory(dir);
            }

            string tmp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            File.WriteAllText(tmp, content);
            File.Move(tmp, path, overwrite: true);
        }
    }

    public sealed class PetAnimDef
    {
        [JsonPropertyName("row")]
        public int Row { get; set; }

        [JsonPropertyName("frames")]
        public int Frames { get; set; } = 4;

        [JsonPropertyName("frameMs")]
        public int FrameMs { get; set; } = 220;
    }

    public sealed class PetManifest
    {
        [JsonPropertyName("id")]
        public string Id { get; set; } = "cletus";

        [JsonPropertyName("name")]
        public string Name { get; set; } = "Cletus";

        [JsonPropertyName("tagline")]
        public string Tagline { get; set; } = "Happy snorty snotty pug bud";

        [JsonPropertyName("spritesheet")]
        public string Spritesheet { get; set; } = "spritesheet.png";

        [JsonPropertyName("frameWidth")]
        public int FrameWidth { get; set; } = 32;

        [JsonPropertyName("frameHeight")]
        public int FrameHeight { get; set; } = 32;

        [JsonPropertyName("defaultScale")]
        public double DefaultScale { get; set; } = 3.5;

        [JsonPropertyName("idleQuips")]
        public List<string> IdleQuips { get; set; } = new List<string>();

        [JsonPropertyName("animations")]
        public Dictionary<string, PetAnimDef> Animations { get; set; } =
            new Dictionary<string, PetAnimDef>(StringComparer.OrdinalIgnoreCase);
    }

    public sealed class PetLiveState
    {
        [JsonPropertyName("state")]
        public string State { get; set; } = "idle";

        [JsonPropertyName("detail")]
        public string Detail { get; set; } = string.Empty;

        [JsonPropertyName("tool")]
        public string Tool { get; set; } = string.Empty;

        [JsonPropertyName("conversationId")]
        public string ConversationId { get; set; } = string.Empty;

        [JsonPropertyName("updatedAt")]
        public string UpdatedAt { get; set; } = string.Empty;
    }

    public sealed class PetCommand
    {
        [JsonPropertyName("id")]
        public string Id { get; set; } = string.Empty;

        [JsonPropertyName("action")]
        public string Action { get; set; } = string.Empty;

        [JsonPropertyName("petId")]
        public string? PetId { get; set; }

        [JsonPropertyName("state")]
        public string? State { get; set; }

        [JsonPropertyName("message")]
        public string? Message { get; set; }
    }

    public sealed class UserSettings
    {
        [JsonPropertyName("activePetId")]
        public string ActivePetId { get; set; } = "cletus";

        [JsonPropertyName("left")]
        public double? Left { get; set; }

        [JsonPropertyName("top")]
        public double? Top { get; set; }

        [JsonPropertyName("isMiniMode")]
        public bool IsMiniMode { get; set; }

        [JsonPropertyName("isTucked")]
        public bool IsTucked { get; set; }

        [JsonPropertyName("tuckedSide")]
        public string TuckedSide { get; set; } = "right";

        [JsonPropertyName("roamEnabled")]
        public bool RoamEnabled { get; set; } = true;

        [JsonPropertyName("scale")]
        public double Scale { get; set; } = 3.5;

        public static UserSettings Load(string path)
        {
            try
            {
                if (File.Exists(path))
                {
                    using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                    using var sr = new StreamReader(fs);
                    string json = sr.ReadToEnd();
                    return JsonSerializer.Deserialize<UserSettings>(json, PetJson.ReadOptions) ?? new UserSettings();
                }
            }
            catch
            {
            }

            return new UserSettings();
        }

        public void Save(string path)
        {
            try
            {
                string json = JsonSerializer.Serialize(this, PetJson.WriteOptions);
                PetJson.WriteAtomic(path, json);
            }
            catch
            {
            }
        }
    }
}
