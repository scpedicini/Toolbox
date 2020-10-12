using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Management;
using System.ServiceProcess;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace Toolbox
{
    public class ProcessLibrary
    {

		public static bool IsProcessRunning(int pid)
		{
			var running = false;

			try
			{
				using (var p = Process.GetProcessById(pid))
				{
					running = !p.HasExited;
				}
			}
			catch (Exception ex)
			{

			}

			return running;
		}

		// proper way to shutdown a service
		// technically we should wait around to make sure this kills the service properly

		public static void ShutdownServiceByName(string serviceName)
		{
			var alreadyStopped = false;
			using (var service = new ServiceController(serviceName))
			{
				if (service.Status != ServiceControllerStatus.Stopped && service.Status != ServiceControllerStatus.StopPending)
				{
					service.Stop();
				}
				else
				{
					alreadyStopped = true;
				}
			}

			if (!alreadyStopped)
			{
				// write a wait-loop async here
				Thread.Sleep(5000);

				var serviceStopped = false;
				// verify that the service is stopped
				using (var service = new ServiceController(serviceName))
				{
					serviceStopped = service.Status == ServiceControllerStatus.Stopped || service.Status == ServiceControllerStatus.StopPending;
				}

				if (!serviceStopped)
				{
					var pid = GetProcessIdByServiceName(serviceName);
					KillProcessById(pid);
				}
			}
		}

		public static void KillProcessById(int pid)
		{
			if (!IsProcessRunning(pid)) return;

			try
			{
				using (var p = Process.GetProcessById(pid))
				{
					p.Kill();
				}
			}
			catch (Exception ex)
			{

			}

			if (!IsProcessRunning(pid)) return;


			try
			{

				//Try to terminate the service using taskkill command
				using (var p = new Process())
				{
					p.StartInfo = new ProcessStartInfo
					{
						FileName = "cmd.exe",
						CreateNoWindow = true,
						UseShellExecute = false,
						Arguments = string.Format("/c taskkill /pid {0} /f", p.Id)
					};
					p.Start();
					p.WaitForExit(10000);
				}
			}
			catch (Exception ex)
			{

			}

			if (!IsProcessRunning(pid)) return;

			try
			{
				// try again
				using (var p = new Process())
				{
					p.StartInfo = new ProcessStartInfo
					{
						FileName = "net.exe",
						CreateNoWindow = true,
						UseShellExecute = false,
						Arguments = string.Format("stop {0}", p.ProcessName)
					};
					p.Start();
					p.WaitForExit(10000);
				}

			}
			catch (Exception ex)
			{

			}


		}

		private static int GetProcessIdByServiceName(string serviceName)
		{

			string qry = $"SELECT PROCESSID FROM WIN32_SERVICE WHERE NAME = '{serviceName}'";
			var searcher = new ManagementObjectSearcher(qry);
			var managementObjects = new ManagementObjectSearcher(qry).Get();

			if (managementObjects.Count != 1)
				throw new InvalidOperationException($"'{serviceName}' - expected to find one process for service but found {managementObjects.Count}.");

			int processId = 0;

			foreach (ManagementObject mngntObj in managementObjects)
				processId = (int)(uint)mngntObj["PROCESSID"];

			if (processId == 0)
				throw new InvalidOperationException($"{serviceName} - process ID for service is 0. Possible reason is the service is already stopped.");

			return processId;
		}




	}
}
