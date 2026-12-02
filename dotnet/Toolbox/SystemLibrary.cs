using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace Toolbox
{
    public static class SystemLibrary
    {
    
        public async static Task<(string StandardOutput, string StandardError)> RunDosCommandAsync(CancellationToken token, string file, string args, int timeout = int.MaxValue, string workingDir = null, Action<string> eventOutput = null)
        {
            var task = Task.Run<(string, string)>(() => RunDosCommand(file, args, timeout, workingDir, eventOutput), token);
            (var stdout, var stderr) = await task;

            return (stdout, stderr);
        }

        /// <summary>
        /// Blocking call for running a dos command
        /// </summary>
        /// <param name="file"></param>
        /// <param name="args"></param>
        /// <param name="timeout"></param>
        /// <param name="workingDir"></param>
        /// <returns></returns>
        public static (string StandardOutput, string StandardError) RunDosCommand(string file, string args, int timeout = int.MaxValue, string workingDir = null, Action<string> eventOutput = null)
        {
            string stdout = null;
            string stderr = null;

            using (AutoResetEvent outputWaitHandle = new AutoResetEvent(false))
            using (AutoResetEvent errorWaitHandle = new AutoResetEvent(false))
            {
                using (Process process = new Process())
                {
                    //process.StartInfo.StandardErrorEncoding = process.StartInfo.StandardOutputEncoding = Encoding.GetEncoding(65001);
                    process.StartInfo.FileName = file;
                    process.StartInfo.Arguments = args;
                    process.StartInfo.UseShellExecute = false;
                    process.StartInfo.RedirectStandardOutput = true;
                    process.StartInfo.RedirectStandardError = true;
                    process.StartInfo.CreateNoWindow = true;
                    process.StartInfo.WorkingDirectory = workingDir ?? process.StartInfo.WorkingDirectory;
                    StringBuilder output = new StringBuilder();
                    StringBuilder error = new StringBuilder();

                    // the problem is that if you redirect StandardOutput and/or StandardError the internal buffer can become full so you must use async reads.
                    process.OutputDataReceived += (sender, e) =>
                    {
                        if (e.Data == null)
                        {
                            outputWaitHandle.Set();
                        }
                        else
                        {
                            eventOutput?.Invoke(e.Data);
                            output.AppendLine(e.Data);
                        }
                    };

                    process.ErrorDataReceived += (sender, e) =>
                    {
                        if (e.Data == null)
                        {
                            errorWaitHandle.Set();
                        }
                        else
                        {
                            eventOutput?.Invoke(e.Data);
                            error.AppendLine(e.Data);
                        }
                    };
                    process.Start();
                    process.BeginOutputReadLine();
                    process.BeginErrorReadLine();
                    if (process.WaitForExit(timeout) && outputWaitHandle.WaitOne(timeout) && errorWaitHandle.WaitOne(timeout))
                    {
                        // Process completed. Check process.ExitCode here.
                        stderr = error.ToString();
                        stdout = output.ToString();
                    }
                    else
                    {
                        // Timed out.
                        ProcessLibrary.KillProcessById(process.Id);
                        throw new TimeoutException($"{file} process timed out.");
                    }
                }
            }

            return (stdout, stderr);
        }


        public static byte[] RunBinaryDosCommand(string file, string args, string workingDir = null)
        {
            byte[] data = null;

            using (Process process = new Process())
            {
                //process.StartInfo.StandardOutputEncoding = Encoding.GetEncoding(850);

                process.StartInfo.FileName = file;
                process.StartInfo.Arguments = args;
                process.StartInfo.UseShellExecute = false;
                process.StartInfo.RedirectStandardOutput = true;
                process.StartInfo.RedirectStandardError = true;
                process.StartInfo.RedirectStandardInput = false;
                process.StartInfo.CreateNoWindow = true;
                process.StartInfo.WorkingDirectory = workingDir ?? process.StartInfo.WorkingDirectory;
                process.Start();
                // TODO this system needs a timeout

                // Prepare to read each alignment(binary)
                using (var br = new BinaryReader(process.StandardOutput.BaseStream))
                using (var ms = new MemoryStream())
                {
                    var buffer = new byte[4096];
                    var bytesread = 0;
                    while ((bytesread = br.Read(buffer, 0, buffer.Length)) > 0)
                        ms.Write(buffer, 0, bytesread);

                    data = ms.ToArray();
                }

            }

            return data;
        }


        public static byte[] RunBinaryDosCommandAsync(string file, string args, TimeSpan timeout, string workingDir = null)
        {

            byte[] retData = null;

            using (var process = new Process())
            {
                var psinfo = new ProcessStartInfo();

                psinfo.FileName = file;
                psinfo.Arguments = args;
                psinfo.UseShellExecute = false;
                psinfo.RedirectStandardOutput = true;
                psinfo.RedirectStandardError = true;
                psinfo.RedirectStandardInput = false;
                psinfo.CreateNoWindow = true;

                psinfo.WorkingDirectory = workingDir ?? process.StartInfo.WorkingDirectory;
                process.StartInfo = psinfo;

                timeout = TimeSpan.FromTicks((long)(timeout.Ticks * 0.3d));

                if (process.Start())
                {
                    CancellationTokenSource cts = new CancellationTokenSource();

                    var stdOutTask = Task.Run<byte[]>(() =>
                    {
                        byte[] data = null;
                        try
                        {
                            Console.WriteLine($"{Task.CurrentId}: Std Out Binary reader started");
                            using (var br = new BinaryReader(process.StandardOutput.BaseStream))
                            using (var ms = new MemoryStream())
                            {
                                var buffer = new byte[4096];
                                var bytesread = 0;
                                while ((bytesread = br.Read(buffer, 0, buffer.Length)) > 0)
                                {
                                    Console.WriteLine($"{Task.CurrentId}: Std Out Bytes Read: {bytesread}");
                                    ms.Write(buffer, 0, bytesread);
                                    cts.Token.ThrowIfCancellationRequested();
                                }
                                data = ms.ToArray();
                            }

                            Console.WriteLine($"{Task.CurrentId}: Std Out Binary reader finished");
                        }
                        catch (Exception ex)
                        {

                        }
                        return data;
                    }, cts.Token);



                    var stdErrTask = Task.Run<byte[]>(() =>
                    {
                        byte[] data = null;
                        try
                        {
                            Console.WriteLine($"{Task.CurrentId}: Std Err Binary reader started");
                            using (var br = new BinaryReader(process.StandardError.BaseStream))
                            using (var ms = new MemoryStream())
                            {
                                var buffer = new byte[4096];
                                var bytesread = 0;
                                while ((bytesread = br.Read(buffer, 0, buffer.Length)) > 0)
                                {
                                    cts.Token.ThrowIfCancellationRequested();
                                    Console.WriteLine($"{Task.CurrentId}: Std Err Bytes Read: {bytesread}");
                                    ms.Write(buffer, 0, bytesread);
                                }
                                data = ms.ToArray();
                            }

                            Console.WriteLine($"{Task.CurrentId}: Std Err Binary reader finished");
                        }
                        catch (Exception ex)
                        {

                        }

                        return data;
                    }, cts.Token);

                    if (Task.WaitAll(new[] { stdOutTask, stdErrTask }, timeout))
                    {
                        retData = stdOutTask.Result;
                    }
                    else
                    {
                        cts.Cancel();
                        Task.WaitAll(new[] { stdOutTask, stdErrTask }, timeout);
                    }

                    Console.WriteLine($"{Task.CurrentId}: WaitForExit");

                    if (!process.WaitForExit((int)timeout.TotalMilliseconds))
                        process.Kill();
                }

                process.Close();
                process.Dispose();


                Console.WriteLine($"{Task.CurrentId}: Process Exited");
            }

            return retData;
        }



    }
}
