using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace Toolbox
{
    public class IPCListener
    {
        public Action<string> DataReceivedCallback;
        private Task TaskListener;
        CancellationTokenSource CTS;
        private readonly string PipeName;
        private readonly bool AutomaticReconnect;
        readonly object callbackLock = new object();
        readonly object queueLock = new object();
        bool IsReady = false;
        StreamWriter Writer;

        Queue<string> PendingSendData;
        

        // using named pipes
        public IPCListener(string pipeName, bool automaticReconnect)
        {
            AutomaticReconnect = true;
            PipeName = pipeName;
            Writer = null;
            PendingSendData = new Queue<string>();
            AutomaticReconnect = automaticReconnect;
        }

        private void ListeningTaskMethod()
        {
            while (true)
            {

                try
                {
                    using (var clientStream = new NamedPipeClientStream(".", PipeName, PipeDirection.InOut, PipeOptions.Asynchronous))
                    {

                        clientStream.Connect();
                        var reader = new StreamReader(clientStream);
                        Writer = new StreamWriter(clientStream);
                        IsReady = true;

                        while (true) { 

                            //if (!clientStream.IsConnected) // somehow the stream got broken, we need to reconnect immediately
                            //{
                            //    if (AutomaticReconnect)
                            //        clientStream.Connect();
                            //    else
                            //        break;
                            //}

                            var line = reader.ReadLine(); // blocking
                            if (!string.IsNullOrWhiteSpace(line))
                            {
                                Debug.WriteLine($"IPCListener for {PipeName} got: {line}");
                                lock (callbackLock)
                                {
                                    DataReceivedCallback?.Invoke(line);
                                }
                            }


                            Thread.Sleep(10);

                        }

                    }
                }
                catch (OperationCanceledException ex)
                {
                    // somebody stopped the IPC Listener
                    Debug.WriteLine(ex.Message);
                    break;
                }
                catch (Exception ex)
                {
                    Debug.WriteLine(ex.Message);
                }
                finally
                {
                    lock(queueLock) {
                        IsReady = false;
                        Writer = null;
                    }
                }

            }
        }


      

        public void SendData(string data)
        {
            //lock (queueLock)
            //{
            //    PendingSendData.Enqueue(data);
            //}
            lock (queueLock)
            {
                if (IsReady && Writer != null)
                {
                    try
                    {
                        Writer.WriteLine(data); // consider asyncing this
                        Writer.Flush();
                    }
                    catch (ObjectDisposedException ex)
                    {
                        Debug.WriteLine(ex.Message);
                    }
                    catch (IOException ex)
                    {
                        Debug.WriteLine(ex.Message);
                    }
                    catch (Exception ex)
                    {
                        Debug.WriteLine(ex.Message);
                    }
                    finally
                    {

                    }
                }
            }
        }

        public void StartListening()
        {
            if (TaskListener != null && TaskListener.Status == TaskStatus.Running)
            {
                CTS.Cancel();
            }

            CTS = new CancellationTokenSource();
            TaskListener = new Task(ListeningTaskMethod, CTS.Token);
            TaskListener.Start();
        }

        public void StopListening()
        {
            if (TaskListener != null && TaskListener.Status == TaskStatus.Running)
            {
                CTS.Cancel();
            }
        }


        public void RegisterCallback(Action<string> callback)
        {
            lock (callbackLock)
            {
                DataReceivedCallback = callback;
            }
        }

        public void DeregisterCallback()
        {
            lock (callbackLock)
            {
                DataReceivedCallback = null;
            }
        }

    }

}
