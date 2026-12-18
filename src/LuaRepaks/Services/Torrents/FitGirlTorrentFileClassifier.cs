using System.IO;
using LuaToolsGui.Models;

namespace LuaToolsGui.Services.Torrents;

/// <summary>
/// Classifies files inside FitGirl and general repack torrents so users can selectively skip
/// optional voice/language packs, 4K videos, or bonus OSTs/extras with one click.
/// </summary>
public static class FitGirlTorrentFileClassifier
{
    private static readonly char[] TokenSeparators = ['-', '_', '.', ' ', '/', '\\', '(', ')', '[', ']'];

    private static readonly HashSet<string> VoiceLanguageTokens = new(StringComparer.OrdinalIgnoreCase)
    {
        "english", "eng", "french", "fre", "fra", "german", "ger", "deu",
        "spanish", "spa", "latam", "mexican", "castilian", "italian", "ita",
        "russian", "rus", "japanese", "jap", "jpn", "chinese", "chi", "chs", "cht", "mandarin", "simplified", "traditional",
        "korean", "kor", "polish", "pol", "portuguese", "por", "brazilian", "ptbr", "brazil",
        "arabic", "ara", "turkish", "tur", "ukrainian", "ukr", "czech", "cze",
        "dutch", "dut", "swedish", "swe", "hungarian", "hun", "thai", "vietnamese", "finnish", "norwegian", "danish", "greek",
        "voice", "voices", "voiceover", "voiceovers", "vo", "dub", "dubs", "speech", "lang", "languages", "commentary",
    };

    private static readonly HashSet<string> Video4kTokens = new(StringComparer.OrdinalIgnoreCase)
    {
        "4k", "2k", "uhd", "2160p", "1440p", "hires", "highres", "hi-res", "lossless",
        "video", "videos", "movie", "movies", "cutscene", "cutscenes", "credits", "attract", "textures", "hd",
    };

    private static readonly HashSet<string> BonusOstTokens = new(StringComparer.OrdinalIgnoreCase)
    {
        "ost", "soundtrack", "soundtracks", "bonus", "artbook", "artbooks",
        "wallpaper", "wallpapers", "goodies", "extra", "extras", "deluxe",
        "manual", "comic", "comics", "novel", "art", "music", "making", "flac", "mp3", "digital",
    };

    public static TorrentFileCategory Classify(string relativePath)
    {
        if (string.IsNullOrWhiteSpace(relativePath))
            return TorrentFileCategory.Required;

        string normalized = relativePath.Replace('\\', '/').Trim('/');
        string fileName = Path.GetFileName(normalized);
        string lowerFile = fileName.ToLowerInvariant();
        string lowerPath = normalized.ToLowerInvariant();

        string[] fileTokens = Tokenize(lowerFile);
        string[] pathTokens = Tokenize(lowerPath);

        bool isFgOptional = lowerFile.StartsWith("fg-optional-", StringComparison.Ordinal) ||
                            lowerFile.StartsWith("optional-", StringComparison.Ordinal);
        bool isFgSelective = lowerFile.StartsWith("fg-selective-", StringComparison.Ordinal) ||
                             lowerFile.StartsWith("selective-", StringComparison.Ordinal);
        bool inOptionalFolder = pathTokens.Contains("optional") || pathTokens.Contains("selective");

        // Core FitGirl numbered archives (fg-01.bin, fg-02.bin) & setup/verification tools are always required.
        if (IsCoreFitGirlArchive(lowerFile))
            return TorrentFileCategory.Required;

        if (isFgSelective)
        {
            if (HasAnyToken(fileTokens, Video4kTokens))
                return TorrentFileCategory.Optional4kVideos;
            if (HasAnyToken(fileTokens, BonusOstTokens))
                return TorrentFileCategory.OptionalBonusOst;
            return TorrentFileCategory.OptionalVoicePack;
        }

        if (isFgOptional)
        {
            if (HasAnyToken(fileTokens, Video4kTokens) || lowerFile.Contains("4k", StringComparison.Ordinal))
                return TorrentFileCategory.Optional4kVideos;
            if (HasAnyToken(fileTokens, BonusOstTokens))
                return TorrentFileCategory.OptionalBonusOst;
            if (HasAnyToken(fileTokens, VoiceLanguageTokens))
                return TorrentFileCategory.OptionalVoicePack;
            return TorrentFileCategory.OptionalOther;
        }

        if (inOptionalFolder)
        {
            string[] scopedTokens = GetTokensFromOptionalSegment(lowerPath);
            if (HasAnyToken(scopedTokens, Video4kTokens) || lowerFile.Contains("4k", StringComparison.Ordinal))
                return TorrentFileCategory.Optional4kVideos;
            if (HasAnyToken(scopedTokens, BonusOstTokens))
                return TorrentFileCategory.OptionalBonusOst;
            if (HasAnyToken(scopedTokens, VoiceLanguageTokens))
                return TorrentFileCategory.OptionalVoicePack;
            return TorrentFileCategory.OptionalOther;
        }

        // General non-fg-* torrents (Custom Hydra sources, scene/P2P extras folders):
        // Strip the top-level game title folder so titles like "Game [4K Soundtrack Edition]" don't misclassify core files.
        string innerPath = StripRootFolderIfNested(lowerPath);
        string[] innerTokens = Tokenize(innerPath);

        if (HasStrongFolderOrFileBonusMatch(innerPath, innerTokens, fileTokens))
            return TorrentFileCategory.OptionalBonusOst;

        if (HasStrong4kVideoMatch(innerPath, innerTokens, fileTokens))
            return TorrentFileCategory.Optional4kVideos;

        if (HasStrongVoicePackMatch(innerPath, innerTokens))
            return TorrentFileCategory.OptionalVoicePack;

        return TorrentFileCategory.Required;
    }

    public static bool IsEnglishVoicePack(string relativePath)
    {
        if (string.IsNullOrWhiteSpace(relativePath)) return false;
        string[] tokens = Tokenize(Path.GetFileName(relativePath).ToLowerInvariant());
        return tokens.Any(t => t is "english" or "eng");
    }

    public static bool ShouldSelectForPreset(
        string relativePath,
        TorrentFileCategory category,
        TorrentFileSelectionPreset preset,
        bool currentlySelected = true) =>
        preset switch
        {
            TorrentFileSelectionPreset.All => true,
            TorrentFileSelectionPreset.CoreOnly => category == TorrentFileCategory.Required,
            TorrentFileSelectionPreset.CoreAndEnglish =>
                category == TorrentFileCategory.Required ||
                (category == TorrentFileCategory.OptionalVoicePack && IsEnglishVoicePack(relativePath)),
            TorrentFileSelectionPreset.SkipAllOptional => category == TorrentFileCategory.Required,
            TorrentFileSelectionPreset.SkipVoicePacks =>
                currentlySelected && (category != TorrentFileCategory.OptionalVoicePack || IsEnglishVoicePack(relativePath)),
            TorrentFileSelectionPreset.Skip4kVideos =>
                currentlySelected && category != TorrentFileCategory.Optional4kVideos,
            TorrentFileSelectionPreset.SkipBonusOst =>
                currentlySelected && category != TorrentFileCategory.OptionalBonusOst,
            _ => currentlySelected,
        };

    public static string GetCategoryLabel(TorrentFileCategory category) => category switch
    {
        TorrentFileCategory.OptionalVoicePack => "Voice Pack",
        TorrentFileCategory.Optional4kVideos => "4K / Video",
        TorrentFileCategory.OptionalBonusOst => "Bonus / OST",
        TorrentFileCategory.OptionalOther => "Optional",
        _ => "Core",
    };

    public static string GetCategoryAccentHex(TorrentFileCategory category) => category switch
    {
        TorrentFileCategory.OptionalVoicePack => "#38BDF8",
        TorrentFileCategory.Optional4kVideos => "#F59E0B",
        TorrentFileCategory.OptionalBonusOst => "#EC4899",
        TorrentFileCategory.OptionalOther => "#A1A1AA",
        _ => "#10B981",
    };

    private static bool IsCoreFitGirlArchive(string lowerFile)
    {
        if (lowerFile is "setup.exe" or "quicksfv.exe" or "quicksfv.ini" or "verify bin files before installation.bat")
            return true;

        if (lowerFile.StartsWith("fg-", StringComparison.Ordinal) &&
            lowerFile.Length >= 6 &&
            char.IsDigit(lowerFile[3]) &&
            char.IsDigit(lowerFile[4]))
        {
            return true;
        }

        return false;
    }

    private static bool HasStrongFolderOrFileBonusMatch(string lowerPath, string[] pathTokens, string[] fileTokens)
    {
        if (pathTokens.Any(t => t is "ost" or "soundtrack" or "soundtracks" or "artbook" or "artbooks" or "goodies" or "wallpapers"))
            return true;
        if (lowerPath.Contains("bonus content", StringComparison.Ordinal) ||
            lowerPath.Contains("bonus ost", StringComparison.Ordinal) ||
            lowerPath.Contains("digital extras", StringComparison.Ordinal))
            return true;
        return fileTokens.Contains("bonus") && (fileTokens.Contains("ost") || fileTokens.Contains("soundtrack") || fileTokens.Contains("artbook"));
    }

    private static bool HasStrong4kVideoMatch(string lowerPath, string[] pathTokens, string[] fileTokens)
    {
        if (lowerPath.Contains("4k video", StringComparison.Ordinal) ||
            lowerPath.Contains("4k-video", StringComparison.Ordinal) ||
            lowerPath.Contains("2k video", StringComparison.Ordinal) ||
            lowerPath.Contains("2k-video", StringComparison.Ordinal) ||
            lowerPath.Contains("uhd video", StringComparison.Ordinal) ||
            lowerPath.Contains("lossless video", StringComparison.Ordinal) ||
            lowerPath.Contains("hd textures", StringComparison.Ordinal) ||
            lowerPath.Contains("hd-textures", StringComparison.Ordinal) ||
            lowerPath.Contains("4k textures", StringComparison.Ordinal) ||
            lowerPath.Contains("4k-textures", StringComparison.Ordinal))
            return true;
        return (fileTokens.Contains("4k") || fileTokens.Contains("2k") || fileTokens.Contains("uhd")) &&
               (fileTokens.Contains("videos") || fileTokens.Contains("movies") || fileTokens.Contains("cutscenes") || fileTokens.Contains("textures"));
    }

    private static bool HasStrongVoicePackMatch(string lowerPath, string[] pathTokens) =>
        lowerPath.Contains("voice pack", StringComparison.Ordinal) ||
        lowerPath.Contains("voicepack", StringComparison.Ordinal) ||
        lowerPath.Contains("language pack", StringComparison.Ordinal) ||
        lowerPath.Contains("langpack", StringComparison.Ordinal) ||
        (pathTokens.Contains("voices") && pathTokens.Contains("optional"));

    private static string StripRootFolderIfNested(string lowerPath)
    {
        int slash = lowerPath.IndexOf('/');
        return slash >= 0 && slash < lowerPath.Length - 1 ? lowerPath[(slash + 1)..] : lowerPath;
    }

    private static string[] GetTokensFromOptionalSegment(string lowerPath)
    {
        string[] segments = lowerPath.Split('/', StringSplitOptions.RemoveEmptyEntries);
        for (int i = 0; i < segments.Length; i++)
        {
            var segTokens = Tokenize(segments[i]);
            if (segTokens.Contains("optional") || segTokens.Contains("selective"))
                return Tokenize(string.Join('/', segments[i..]));
        }
        return Tokenize(StripRootFolderIfNested(lowerPath));
    }

    private static bool HasAnyToken(string[] tokens, HashSet<string> set) =>
        tokens.Any(set.Contains);

    private static string[] Tokenize(string value) =>
        value.Split(TokenSeparators, StringSplitOptions.RemoveEmptyEntries);
}
