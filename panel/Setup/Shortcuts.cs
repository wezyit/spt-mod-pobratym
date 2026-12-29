namespace Pobratym.Panel.Setup;

public static class Shortcuts
{
    /// <summary>"Pobratym" on the desktop and in the Start menu, for this user only.</summary>
    public static void Create(string program)
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        try
        {
            dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell", true)!)!;
            foreach (var place in new[] { Environment.SpecialFolder.DesktopDirectory, Environment.SpecialFolder.Programs })
            {
                var shortcut = shell.CreateShortcut(Path.Combine(Environment.GetFolderPath(place), "Pobratym.lnk"));
                shortcut.TargetPath = program;
                shortcut.WorkingDirectory = Path.GetDirectoryName(program);
                shortcut.Description = "Pannello di Pobratym";
                shortcut.Save();
            }
        }
        catch (Exception e)
        {
            throw new SetupException($"Non riesco a creare i collegamenti: {e.Message} Il pannello si apre da {program}");
        }
    }
}
