using System.Collections.Generic;
using System.IO;
using BepInEx;
using Mono.Cecil;

namespace AviassemblyMultiplayerUpdater
{
    /// <summary>
    /// Runs before any mod loads, so the mod's file is not in use. Puts a downloaded update in place of the old one.
    /// </summary>
    public static class Updater
    {
        // BepInEx reads this before it loads the plugins, which is the moment to swap the file.
        public static IEnumerable<string> TargetDLLs
        {
            get { Swap(); return new string[0]; }
        }

        public static void Patch(AssemblyDefinition assembly) { }

        static void Swap()
        {
            try
            {
                foreach (var staged in Directory.GetFiles(Paths.PluginPath, "AviassemblyMultiplayer.dll.new", SearchOption.AllDirectories))
                {
                    var target = staged.Substring(0, staged.Length - ".new".Length);
                    File.Copy(staged, target, true);
                    File.Delete(staged);
                    File.Delete(staged + ".version");
                }
            }
            catch (System.Exception) { /* try again at the next start */ }
        }
    }
}
