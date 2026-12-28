using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace DeliveryGame.Gameplay
{
    // Loaded scene traversal also includes inactive markers; never searches prefab assets.
    public static class GameplaySceneObjects
    {
        public static IEnumerable<T> All<T>() where T : Component
        {
            for (int i = 0; i < SceneManager.sceneCount; i++)
            {
                var scene = SceneManager.GetSceneAt(i);
                if (!scene.isLoaded) continue;
                foreach (var root in scene.GetRootGameObjects())
                foreach (var component in root.GetComponentsInChildren<T>(true)) yield return component;
            }
        }
        public static T First<T>() where T : Component
        {
            foreach (var component in All<T>()) return component;
            return null;
        }
        public static Transform Named(string name)
        {
            foreach (var t in All<Transform>()) if (t.name == name) return t;
            return null;
        }
    }
}
