using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace Toolbox
{
    public class IOLibrary
    {
        private static Int32 MAX_FILEPATH_LENGTH = 259;

        public static string SanitizeFilename(string name)
        {
            return new string(name.Trim().AsEnumerable<char>().Where(c => !Path.GetInvalidPathChars().Contains(c) && !Path.GetInvalidFileNameChars().Contains(c)).ToArray());
        }

        public static void SafeDelete(string file)
        {
            try
            {
                if (File.Exists(file)) File.Delete(file);
            }
            catch
            {

            }
        }

        /// <summary>
        /// 
        /// </summary>
        /// <param name="filename">Relative filename</param>
        /// <param name="ext">Don't include period</param>
        /// <param name="path">Path null means working directory</param>
        /// <returns></returns>
        public static string GetUniqueValidFilename(String filename, String ext, String path = null)
        {
            if (String.IsNullOrWhiteSpace(path)) path = Directory.GetCurrentDirectory();
            if (path[path.Length - 1] != Path.DirectorySeparatorChar) path = path + Path.DirectorySeparatorChar;

            Int32 max_path = MAX_FILEPATH_LENGTH - path.Length;


            // TODO This isn't strictly accurate. 
            // From extensive testing it seems like the "filename.ext" (sans path) can be 255 chars in Windows 10
            ext = String.Format(".{0}", ext);
            Int32 removeChars = (filename.Length + ext.Length) - max_path;
            if (removeChars > 0) filename = filename.Substring(0, filename.Length - removeChars);

            // also check for newline characters \n and \r
            //char[] invalidfilenamechars = Path.GetInvalidFileNameChars();
            //char[] newlinechars = { '\n', '\r' };
            //char[] invalidchars = invalidfilenamechars.Concat(newlinechars).ToArray();

            var pattern = "[" + string.Join("", Path.GetInvalidFileNameChars().Concat(Path.GetInvalidPathChars()).Select(c => "\\" + c.ToString())) + "]";
            filename = Regex.Replace(filename, pattern, "_");
            ext = Regex.Replace(ext, pattern, "_");

            int i = 1;
            String new_filename = String.Format("{0}{1}", filename, ext);
            String suffix = " - ";

            while (File.Exists(Path.Combine(path, new_filename)))
            {
                removeChars = (filename.Length + suffix.Length + i.ToString().Length + ext.Length) - max_path;
                if (removeChars > 0) filename = filename.Substring(0, filename.Length - removeChars);
                new_filename = String.Format("{0}{1}{2}{3}", filename, suffix, i.ToString(), ext);
                i++;
            }

            new_filename = Path.Combine(path, new_filename);
            return new_filename;
        }



        /// <summary>
        /// 
        /// </summary>
        /// <param name="args"></param>
        /// <param name="flag"></param>
        /// <param name="expectedArgs">Pass int.MaxValue to take as many arguments as possible</param>
        /// <returns></returns>
        public static (bool success, string[] args, List<string> vals) GetSwitch(string[] args, string flag, int expectedArgs, string stopCondition = null)
        {
            bool greedy = expectedArgs == int.MaxValue;

            bool foundSwitch = false;

            var _args = new List<string>();
            var vals = new List<string>();

            for (int i = 0; i < args.Length; i++)
            {
                if (args[i].Is(flag))
                {
                    foundSwitch = true;
                    _args.AddRange(args.Take(i));
                    int j = i + 1;
                    for (; j < args.Length; j++)
                    {
                        if (expectedArgs == 0 || (stopCondition != null && args[j].StartsWith(stopCondition, StringComparison.OrdinalIgnoreCase))) break;
                        vals.Add(args[j]);
                        expectedArgs--;
                    }

                    _args.AddRange(args.Skip(j));

                    break;
                }

            }

            if (foundSwitch && (greedy || expectedArgs == 0))
                return (foundSwitch, _args.ToArray(), vals);
            else
                return (foundSwitch, args, null);
        }


        public static string GetTempFile(string ext)
        {
            string filename;
            do
            {
                filename = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString() + (!string.IsNullOrWhiteSpace(ext) ? "." + ext : string.Empty));
            }
            while (File.Exists(filename));

            return filename;
        }

        public static bool ComparePaths(string path1, string path2)
        {
            return String.Compare(Path.GetFullPath(path1).Trim('\\'), Path.GetFullPath(path2).Trim('\\'), StringComparison.InvariantCultureIgnoreCase) == 0;
        }

        public static string GetExePath()
        {
            return Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location);
        }

        public static string NormalizePath(string path)
        {
            return Path.GetFullPath(new Uri(path).LocalPath).
                   TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar).
                   ToUpperInvariant();
        }

        /// <summary>
        /// 
        /// </summary>
        /// <param name="path"></param>
        /// <returns>File extension without the period or empty string</returns>
        public static string GetExtension(string path)
        {
            var ext = Path.GetExtension(path);
            return ext != null && ext.Length > 1 ? ext.Substring(1).ToLowerInvariant() : string.Empty;
        }

        // determine the number of decimal places in base 1024 and then divide by 1024^decimalplaces.
        public static String BytesToString(long byteCount)
        {
            string[] suf = { "B", "KB", "MB", "GB", "TB", "PB", "EB" }; //Longs run out around EB

            if (byteCount == 0)
                return "0" + suf[0];

            long bytes = Math.Abs(byteCount);
            int place = Convert.ToInt32(Math.Floor(Math.Log(bytes, 1024)));
            double num = Math.Round(bytes / Math.Pow(1024, place), 1);

            return (Math.Sign(byteCount) * num).ToString() + " " + suf[place];
        }

        public static IEnumerable<string> SafeEnumerateFiles(string path, string searchPattern, SearchOption searchOpt)
        {
            try
            {
                var dirFiles = Enumerable.Empty<string>();
                if (searchOpt == SearchOption.AllDirectories)
                {
                    // bypasses UnauthorizedAccessException  by returning subsets recursively
                    dirFiles = Directory.EnumerateDirectories(path)
                                        .SelectMany(x => SafeEnumerateFiles(x, searchPattern, searchOpt));
                }
                return dirFiles.Concat(Directory.EnumerateFiles(path, searchPattern));
            }
            catch (UnauthorizedAccessException)
            {
                return Enumerable.Empty<string>();
            }
        }


    }
}
