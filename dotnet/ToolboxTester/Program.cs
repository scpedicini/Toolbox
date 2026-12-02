using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Toolbox;
using System.Diagnostics;

namespace ToolboxTester
{
    static class Program
    {

        static void EventOutput(string output)
        {
            Debug.WriteLine(output);
        }

        /// <summary>
        /// The main entry point for the application.
        /// </summary>
        [STAThread]
        static void Main()
        {
            //Application.EnableVisualStyles();
            //Application.SetCompatibleTextRenderingDefault(false);
            //Application.Run(new Form1());
            var cts = new CancellationTokenSource();
            var args = @"-f ""bestvideo[height<=480][vcodec^=avc1]+bestaudio/best[height<=480]"" --merge-output-format mkv --embed-subs --all-subs --add-metadata -o ""F:\temp\yt\output.mkv"" -- y0zZqHOZq7M";
            var result = SystemLibrary.RunDosCommandAsync(cts.Token, @"C:\commandtools\youtube-dl.exe", args, (int)TimeSpan.FromSeconds(4).TotalMilliseconds, null, EventOutput).Result;


            //var replaced = TextLibrary.ReplaceWith("this 'text' has some \"stop\" words", new[] { "'", "\"", "the" }, "");
            Console.WriteLine("Finished");
        }
    }
}
