namespace GamesLauncher.Core.Tests.Fixtures;

/// <summary>
/// Folder shapes modelled on the owner's real games folder. Every file is empty
/// unless a size is given, which only matters where ranking depends on size.
/// </summary>
public static class RealFolderFixtures
{
    public static FixtureTree Build()
    {
        var tree = FixtureTree.Create(
            "AGNow-2.3.21/AGNow/agnow.exe",
            "AGNow-2.3.21/AGNow/readme.txt",
            "AGNow-2.3.21/AGNow/changelog.txt",

            "FreightFate-v1.9.7-windows-portable/FreightFate/FreightFate.exe",
            "FreightFate-v1.9.7-windows-portable/FreightFate/USER_MANUAL.html",
            "FreightFate-v1.9.7-windows-portable/FreightFate/USER_MANUAL.md",
            "FreightFate-v1.9.7-windows-portable/FreightFate/CHANGELOG.md",

            "SuperLiam_windows/Super Liam/Super Liam.exe",
            "SuperLiam_windows/Super Liam/manual.html",

            "wickets-1.3.0-windows-x64/wickets.exe",
            "wickets-1.3.0-windows-x64/README.md",

            // PuertoBravo.exe and its siblings are sized below; these are the zero-byte ones.
            "PuertoBravo_v1.8.3/README_en.txt",
            "PuertoBravo_v1.8.3/LEEME.txt",
            "PuertoBravo_v1.8.3/data/docs/manual_en.html",
            "PuertoBravo_v1.8.3/data/docs/manual_es.html",
            "PuertoBravo_v1.8.3/lib/win32com/readme.html",

            "win-amd64-librw_gl3_glfw-oal/Debug/re3.exe",
            "win-amd64-librw_gl3_glfw-oal/Release/re3.exe",

            "JMaster.Duel.Bot/JMaster Duel Bot.exe",
            "JMaster.Duel.Bot/Python/python.exe",
            "JMaster.Duel.Bot/Python/Scripts/pip.exe",
            "JMaster.Duel.Bot/JDuelBotClient/README.md",

            "Persona.4.Golden.Access.v2.0.0/Persona 4 Golden Access v2.0.0/Apps/p4g.exe",
            "Persona.4.Golden.Access.v2.0.0/Persona 4 Golden Access v2.0.0/Reloaded-II Setup.exe",
            "Persona.4.Golden.Access.v2.0.0/Persona 4 Golden Access v2.0.0/README.md",

            "BlindDuel-1.0/Tolk.dll",
            "BlindDuel-1.0/mods/x.dll",

            "course-of-temptation-desktop/CourseOfTemptation.html",

            "beat_windows/Beatstar.exe",
            "beat_windows/resources/app.asar.unpacked/readme.html",

            "AGNow-2.3.21.zip",
            "millionaire setup.exe",
            "save.bin");

        tree.AddFile("PuertoBravo_v1.8.3/PuertoBravo.exe", 5000);
        tree.AddFile("PuertoBravo_v1.8.3/PuertoBravoServidor.exe", 3000);
        tree.AddFile("PuertoBravo_v1.8.3/PuertoBravoServidorPanel.exe", 2000);
        tree.AddFile("PuertoBravo_v1.8.3/EditorMods.exe", 1000);

        return tree;
    }
}
