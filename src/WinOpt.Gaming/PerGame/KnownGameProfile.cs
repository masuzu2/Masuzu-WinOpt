namespace WinOpt.Gaming.PerGame;

/// <summary>
/// Static metadata describing one game's executable footprint: identifying info plus the candidate
/// install paths we'll probe to find its actual exe(s) on disk.
/// </summary>
public sealed record KnownGameProfile(
    string Id,
    string DisplayName,
    string Glyph,
    string LauncherHint,
    IReadOnlyList<string> CandidateExePaths);

public static class KnownGameProfiles
{
    /// <summary>
    /// Expand <c>%LOCALAPPDATA%</c> + <c>%ProgramFiles(x86)%</c> + <c>%ProgramFiles%</c> in path templates.
    /// </summary>
    private static string E(string p) => Environment.ExpandEnvironmentVariables(p);

    public static readonly IReadOnlyList<KnownGameProfile> All = new[]
    {
        new KnownGameProfile(
            Id: "fivem", DisplayName: "FiveM (GTA V multiplayer)", Glyph: "🚓",
            LauncherHint: "Standalone launcher (rockstar mod)",
            CandidateExePaths: new[]
            {
                E(@"%LOCALAPPDATA%\FiveM\FiveM.exe"),
                E(@"%LOCALAPPDATA%\FiveM\FiveM_b2802_GameProcess.exe"),
                E(@"%LOCALAPPDATA%\FiveM\FiveM_GTAProcess.exe"),
                E(@"%ProgramFiles%\Rockstar Games\Grand Theft Auto V\GTA5.exe"),
                E(@"%ProgramFiles(x86)%\Steam\steamapps\common\Grand Theft Auto V\GTA5.exe"),
            }),

        new KnownGameProfile(
            Id: "valorant", DisplayName: "VALORANT", Glyph: "🎯",
            LauncherHint: "Riot Client",
            CandidateExePaths: new[]
            {
                @"C:\Riot Games\VALORANT\live\VALORANT.exe",
                @"C:\Riot Games\VALORANT\live\ShooterGame\Binaries\Win64\VALORANT-Win64-Shipping.exe",
                @"D:\Riot Games\VALORANT\live\VALORANT.exe",
                @"D:\Riot Games\VALORANT\live\ShooterGame\Binaries\Win64\VALORANT-Win64-Shipping.exe",
            }),

        new KnownGameProfile(
            Id: "cs2", DisplayName: "Counter-Strike 2", Glyph: "🔫",
            LauncherHint: "Steam",
            CandidateExePaths: new[]
            {
                E(@"%ProgramFiles(x86)%\Steam\steamapps\common\Counter-Strike Global Offensive\game\bin\win64\cs2.exe"),
                @"D:\Steam\steamapps\common\Counter-Strike Global Offensive\game\bin\win64\cs2.exe",
                @"D:\SteamLibrary\steamapps\common\Counter-Strike Global Offensive\game\bin\win64\cs2.exe",
                @"E:\Steam\steamapps\common\Counter-Strike Global Offensive\game\bin\win64\cs2.exe",
                @"E:\SteamLibrary\steamapps\common\Counter-Strike Global Offensive\game\bin\win64\cs2.exe",
            }),

        new KnownGameProfile(
            Id: "pubg", DisplayName: "PUBG: Battlegrounds (PB)", Glyph: "🪖",
            LauncherHint: "Steam",
            CandidateExePaths: new[]
            {
                E(@"%ProgramFiles(x86)%\Steam\steamapps\common\PUBG\TslGame\Binaries\Win64\TslGame.exe"),
                @"D:\Steam\steamapps\common\PUBG\TslGame\Binaries\Win64\TslGame.exe",
                @"D:\SteamLibrary\steamapps\common\PUBG\TslGame\Binaries\Win64\TslGame.exe",
                @"E:\Steam\steamapps\common\PUBG\TslGame\Binaries\Win64\TslGame.exe",
                @"E:\SteamLibrary\steamapps\common\PUBG\TslGame\Binaries\Win64\TslGame.exe",
            }),

        new KnownGameProfile(
            Id: "apex", DisplayName: "Apex Legends", Glyph: "🛰",
            LauncherHint: "Steam / EA App / Origin",
            CandidateExePaths: new[]
            {
                E(@"%ProgramFiles(x86)%\Origin Games\Apex\r5apex.exe"),
                E(@"%ProgramFiles%\EA Games\Apex\r5apex.exe"),
                E(@"%ProgramFiles(x86)%\Steam\steamapps\common\Apex Legends\r5apex.exe"),
                E(@"%ProgramFiles(x86)%\Steam\steamapps\common\Apex Legends\r5apex_dx12.exe"),
                @"D:\Steam\steamapps\common\Apex Legends\r5apex.exe",
                @"D:\SteamLibrary\steamapps\common\Apex Legends\r5apex.exe",
                @"E:\Steam\steamapps\common\Apex Legends\r5apex.exe",
            }),

        new KnownGameProfile(
            Id: "r6s", DisplayName: "Rainbow Six Siege", Glyph: "🛡",
            LauncherHint: "Steam / Ubisoft Connect",
            CandidateExePaths: new[]
            {
                E(@"%ProgramFiles(x86)%\Steam\steamapps\common\Tom Clancy's Rainbow Six Siege\RainbowSix.exe"),
                E(@"%ProgramFiles(x86)%\Steam\steamapps\common\Tom Clancy's Rainbow Six Siege\RainbowSix_Vulkan.exe"),
                E(@"%ProgramFiles(x86)%\Ubisoft\Ubisoft Game Launcher\games\Tom Clancy's Rainbow Six Siege\RainbowSix.exe"),
                E(@"%ProgramFiles(x86)%\Ubisoft\Ubisoft Game Launcher\games\Tom Clancy's Rainbow Six Siege\RainbowSix_Vulkan.exe"),
                @"D:\Steam\steamapps\common\Tom Clancy's Rainbow Six Siege\RainbowSix.exe",
                @"D:\Steam\steamapps\common\Tom Clancy's Rainbow Six Siege\RainbowSix_Vulkan.exe",
                @"E:\Steam\steamapps\common\Tom Clancy's Rainbow Six Siege\RainbowSix.exe",
            }),

        new KnownGameProfile(
            Id: "ow2", DisplayName: "Overwatch 2", Glyph: "👁",
            LauncherHint: "Battle.net",
            CandidateExePaths: new[]
            {
                E(@"%ProgramFiles(x86)%\Overwatch\_retail_\Overwatch.exe"),
                E(@"%ProgramFiles%\Battle.net\Games\Overwatch\_retail_\Overwatch.exe"),
                E(@"%ProgramFiles(x86)%\Battle.net\Games\Overwatch\_retail_\Overwatch.exe"),
                @"D:\Battle.net\Games\Overwatch\_retail_\Overwatch.exe",
                @"D:\Games\Overwatch\_retail_\Overwatch.exe",
            }),

        new KnownGameProfile(
            Id: "thefinals", DisplayName: "THE FINALS", Glyph: "🏆",
            LauncherHint: "Steam / Epic",
            CandidateExePaths: new[]
            {
                E(@"%ProgramFiles(x86)%\Steam\steamapps\common\THE FINALS\Discovery\Binaries\Win64\Discovery-Win64-Shipping.exe"),
                E(@"%ProgramFiles%\Epic Games\TheFinals\Discovery\Binaries\Win64\Discovery-Win64-Shipping.exe"),
                E(@"%ProgramFiles%\Epic Games\TheFinals\Discovery\Binaries\Win64\Discovery.exe"),
                @"D:\Steam\steamapps\common\THE FINALS\Discovery\Binaries\Win64\Discovery-Win64-Shipping.exe",
                @"D:\Epic Games\TheFinals\Discovery\Binaries\Win64\Discovery-Win64-Shipping.exe",
                @"E:\Epic Games\TheFinals\Discovery\Binaries\Win64\Discovery-Win64-Shipping.exe",
            }),
    };
}
