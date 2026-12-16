using UnityEngine;
using System.Collections.Generic;

public interface IUpdateObserver
{
    void ObservedUpdate();
}

public class UpdateManager: MonoBehaviour
{
    private static List<IUpdateObserver> _observers = new List<IUpdateObserver>();
    private static List<IUpdateObserver> _pendingObservers = new List<IUpdateObserver>();
    private static int _currentIndex;
    
    private void Update()
    {

        for (_currentIndex = _observers.Count - 1; _currentIndex >= 0; _currentIndex--)
        {
            _observers[_currentIndex].ObservedUpdate();
        }

        // Add pending observers after the loop
        if (_pendingObservers.Count > 0)
        {
            _observers.AddRange(_pendingObservers);
            _pendingObservers.Clear();
        }
    }

    public static void RegisterObserver(IUpdateObserver observer)
    {
        _pendingObservers.Add(observer);
    }

    public static void UnregisterObserver(IUpdateObserver observer)
    {
        // One that enables and disables before the next Update is still only pending. Left there, it would be called after it is destroyed.
        _pendingObservers.Remove(observer);

        int removedIndex = _observers.IndexOf(observer);
        if (removedIndex < 0) return;
        _observers.RemoveAt(removedIndex);
        // Update walks backwards, so only a removal below the current entry moves the ones it has yet to call.
        if (removedIndex < _currentIndex) _currentIndex--;
    }
}



