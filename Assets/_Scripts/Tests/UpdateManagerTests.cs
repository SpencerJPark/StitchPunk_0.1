using System;
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;

namespace StitchPunk.Tests
{
    public class UpdateManagerTests
    {
        private class CountingObserver : IUpdateObserver
        {
            public int updateCount;
            public Action onUpdate;

            public void ObservedUpdate()
            {
                updateCount++;
                onUpdate?.Invoke();
            }
        }

        private readonly List<CountingObserver> registeredObservers = new List<CountingObserver>();
        private GameObject managerObject;
        private UpdateManager updateManager;

        [SetUp]
        public void SetUp()
        {
            managerObject = new GameObject("UpdateManagerTests");
            updateManager = managerObject.AddComponent<UpdateManager>();
        }

        [TearDown]
        public void TearDown()
        {
            foreach (CountingObserver observer in registeredObservers) UpdateManager.UnregisterObserver(observer);
            registeredObservers.Clear();
            UnityEngine.Object.DestroyImmediate(managerObject);
        }

        [Test]
        public void AnObserverRemovedBeforeItsFirstUpdateIsNeverCalled()
        {
            CountingObserver observer = Register();
            UpdateManager.UnregisterObserver(observer);
            RunUpdate();
            RunUpdate();
            Assert.AreEqual(0, observer.updateCount);
        }

        [Test]
        public void AnObserverRemovingItselfDoesNotMakeTheOthersMissAFrame()
        {
            CountingObserver first = Register();
            CountingObserver second = Register();
            CountingObserver leaver = Register();
            RunUpdate();
            leaver.onUpdate = () => UpdateManager.UnregisterObserver(leaver);
            RunUpdate();
            Assert.AreEqual(1, leaver.updateCount);
            Assert.AreEqual(1, second.updateCount);
            Assert.AreEqual(1, first.updateCount);
        }

        private CountingObserver Register()
        {
            CountingObserver observer = new CountingObserver();
            registeredObservers.Add(observer);
            UpdateManager.RegisterObserver(observer);
            return observer;
        }

        private void RunUpdate()
        {
            typeof(UpdateManager).GetMethod("Update", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(updateManager, null);
        }
    }
}
