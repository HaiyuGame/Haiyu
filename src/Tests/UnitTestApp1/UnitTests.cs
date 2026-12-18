using System;
using System.Collections.Generic;
using System.Linq;
using Haiyu.Controls;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Controls;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Microsoft.VisualStudio.TestTools.UnitTesting.AppContainer;

namespace UnitTestApp1
{
    [TestClass]
    public partial class UnitTest1
    {
        [TestMethod]
        public void TestMethod1()
        {
            Assert.AreEqual(0, 0);
        }

        [UITestMethod]
        public void ParticlePauseReasonsAreIndependent()
        {
            var background = new ApplicationBackgroundControl
            {
                Style = (Style)Application.Current.Resources["DefaultApplicationBackgroundControlStyle"],
            };
            background.ApplyTemplate();
            var overlay = FindOverlay(background);
            Assert.IsNotNull(overlay);

            background.SetNavigationPaused(true);
            Assert.IsTrue(overlay.IsPaused);
            background.SetNavigationPaused(false);
            Assert.IsFalse(overlay.IsPaused);

            background.Pause();
            background.SetNavigationPaused(true);
            background.SetNavigationPaused(false);
            Assert.IsTrue(overlay.IsPaused);

            background.SetNavigationPaused(true);
            background.Play();
            Assert.IsTrue(overlay.IsPaused);

            background.SuspendForBackground(releaseStaticSurface: true);
            background.SetNavigationPaused(false);
            Assert.IsTrue(overlay.IsPaused);
            background.ResumeFromBackground();
            Assert.IsFalse(overlay.IsPaused);
        }

        private static AmbientParticleOverlay? FindOverlay(DependencyObject root)
        {
            if (root is AmbientParticleOverlay overlay)
                return overlay;

            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
            {
                var child = FindOverlay(VisualTreeHelper.GetChild(root, i));
                if (child is not null)
                    return child;
            }
            return null;
        }

        // Use the UITestMethod attribute for tests that need to run on the UI thread.
        [UITestMethod]
        public void TestMethod2()
        {
            var grid = new GameSelectionCard();
            Assert.AreEqual(0, grid.MinWidth);
        }
    }
}
