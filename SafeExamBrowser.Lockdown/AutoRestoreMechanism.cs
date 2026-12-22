/*
 * Copyright (c) 2026 ETH Zürich, IT Services
 *
 * This Source Code Form is subject to the terms of the Mozilla Public
 * License, v. 2.0. If a copy of the MPL was not distributed with this
 * file, You can obtain one at http://mozilla.org/MPL/2.0/.
 */

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using SafeExamBrowser.Lockdown.Contracts;
using SafeExamBrowser.Logging.Contracts;

namespace SafeExamBrowser.Lockdown
{
	public class AutoRestoreMechanism : IAutoRestoreMechanism
	{
		private readonly object @lock = new object();
		private readonly object restoreLock = new object();

		private IFeatureConfigurationBackup backup;
		private ILogger logger;
		private ISystemConfigurationUpdate systemConfigurationUpdate;
		private object activeRun;
		private int timeout_ms;

		public AutoRestoreMechanism(
			IFeatureConfigurationBackup backup,
			ILogger logger,
			ISystemConfigurationUpdate systemConfigurationUpdate,
			int timeout_ms)
		{
			if (timeout_ms < 0)
			{
				throw new ArgumentException("Must be 0 or greater!", nameof(timeout_ms));
			}

			this.backup = backup;
			this.logger = logger;
			this.systemConfigurationUpdate = systemConfigurationUpdate;
			this.timeout_ms = timeout_ms;
		}

		public void Start()
		{
			lock (@lock)
			{
				if (activeRun == null)
				{
					var run = new object();

					activeRun = run;
					QueueAutoRestore(() => AutoRestore(run), 0);
					logger.Info("Started auto-restore mechanism.");
				}
				else
				{
					logger.Info("Auto-restore mechanism is already running.");
				}
			}
		}

		public void Stop()
		{
			lock (@lock)
			{
				if (activeRun != null)
				{
					activeRun = null;
					logger.Info("Stopped auto-restore mechanism.");
				}
				else
				{
					logger.Info("Auto-restore mechanism is not running.");
				}
			}
		}

		internal virtual void QueueAutoRestore(Action restore, int delay_ms)
		{
			if (delay_ms == 0)
			{
				Task.Run(restore);
			}
			else
			{
				Task.Delay(delay_ms).ContinueWith(_ => restore(), TaskScheduler.Default);
			}
		}

		private void AutoRestore(object run)
		{
			// Let an in-flight restore finish updating the backup before the next run reads it.
			lock (restoreLock)
			{
				if (!IsStopped(run))
				{
					RestoreConfigurations(run);
				}
			}
		}

		private void RestoreConfigurations(object run)
		{
			var configurations = backup.GetAllConfigurations();
			var hasConfigurations = configurations.Any();
			var success = hasConfigurations && TryRestoreAll(configurations, run);

			lock (@lock)
			{
				if (activeRun != run)
				{
					logger.Info("Auto-restore mechanism was aborted.");
				}
				else if (!hasConfigurations)
				{
					activeRun = null;
					logger.Info("Nothing to restore, stopped auto-restore mechanism.");
				}
				else if (success)
				{
					systemConfigurationUpdate.ExecuteAsync();
				}
				else
				{
					QueueAutoRestore(() => AutoRestore(run), timeout_ms);
				}
			}
		}

		private bool IsStopped(object run)
		{
			lock (@lock)
			{
				return activeRun != run;
			}
		}

		private bool TryRestoreAll(IList<IFeatureConfiguration> configurations, object run)
		{
			var restored = 0;

			logger.Info($"Attempting to restore {configurations.Count} items...");

			foreach (var configuration in configurations)
			{
				if (IsStopped(run))
				{
					return false;
				}

				if (TryRestore(configuration))
				{
					restored++;
				}
			}

			logger.Info($"Restored {restored} of {configurations.Count} items.");

			return restored == configurations.Count;
		}

		private bool TryRestore(IFeatureConfiguration configuration)
		{
			var success = configuration.Restore();

			if (success)
			{
				backup.Delete(configuration);
			}
			else
			{
				logger.Warn($"Failed to restore {configuration}!");
			}

			return success;
		}
	}
}
