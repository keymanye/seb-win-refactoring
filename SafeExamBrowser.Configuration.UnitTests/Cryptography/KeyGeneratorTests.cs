/*
 * Copyright (c) 2026 ETH Zürich, IT Services
 * 
 * This Source Code Form is subject to the terms of the Mozilla Public
 * License, v. 2.0. If a copy of the MPL was not distributed with this
 * file, You can obtain one at http://mozilla.org/MPL/2.0/.
 */

using System;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Moq;
using SafeExamBrowser.Configuration.Contracts;
using SafeExamBrowser.Configuration.Cryptography;
using SafeExamBrowser.Integrity.Contracts;
using SafeExamBrowser.Logging.Contracts;

namespace SafeExamBrowser.Configuration.UnitTests.Cryptography
{
	[TestClass]
	public class KeyGeneratorTests
	{
		private AppConfig appConfig;
		private Mock<IIntegrityModule> integrityModule;
		private Mock<ILogger> logger;
		private KeyGenerator sut;

		[TestInitialize]
		public void Initialize()
		{
			appConfig = new AppConfig();
			integrityModule = new Mock<IIntegrityModule>();
			logger = new Mock<ILogger>();

			sut = new KeyGenerator(appConfig, integrityModule.Object, logger.Object);
		}

		[TestMethod]
		public void CalculateBrowserExamKeyHash_MustFailWithoutUrl()
		{
			Assert.Throws<Exception>(() => sut.CalculateBrowserExamKeyHash(default, default, default));
		}

		[TestMethod]
		public void CalculateConfigurationKeyHash_MustFailWithoutUrl()
		{
			Assert.Throws<Exception>(() => sut.CalculateConfigurationKeyHash(default, default));
		}

		[TestMethod]
		public void ComputeBrowserExamKey_MustReuseKeyInitializedByAnotherCaller()
		{
			var key = "test-key";
			var salt = new byte[] { 1, 2, 3 };

			integrityModule.Setup(m => m.TryCalculateBrowserExamKey(It.IsAny<string>(), It.IsAny<string>(), out key)).Returns(true);
			sut.CalculateBrowserExamKeyHash("configuration", salt, "https://www.safeexambrowser.org");

			// Simulate a caller that missed the cache before another caller initialized it under the lock.
			var result = new PrivateObject(sut).Invoke("ComputeBrowserExamKey", "configuration", salt);

			Assert.AreEqual(key, result);
			integrityModule.Verify(m => m.TryCalculateBrowserExamKey(It.IsAny<string>(), It.IsAny<string>(), out key), Times.Once);
		}

		[TestMethod]
		public void MustAllowForConcurrentKeyHashCalculation()
		{
			var key = default(string);

			Parallel.For(0, 1000, (_) =>
			{
				sut.CalculateBrowserExamKeyHash(default, default, "https://www.safeexambrowser.org");
				sut.CalculateConfigurationKeyHash(default, "https://www.safeexambrowser.org");
			});

			integrityModule.Verify(m => m.TryCalculateBrowserExamKey(It.IsAny<string>(), It.IsAny<string>(), out key), Times.Once);
		}
	}
}
