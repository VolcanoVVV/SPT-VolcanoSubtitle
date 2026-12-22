using System;
using UnityEngine;
using UnityEngine.Events;
using Il2CppInterop.Runtime;
using Il2CppInterop.Runtime.InteropTypes;
using Il2CppInterop.Runtime.InteropTypes.Arrays;

namespace Subtitle.Utils
{
    internal static class UnityCompat
    {
        private static bool s_ScreenSafeAreaAvailable = true;

        internal static Rect GetScreenSafeArea()
        {
            if (s_ScreenSafeAreaAvailable)
            {
                try
                {
                    return Screen.safeArea;
                }
                catch (Exception error)
                {
                    s_ScreenSafeAreaAvailable = false;
                    Plugin.Log?.LogDebug("Screen safe area unavailable, using full screen: " + error.Message);
                }
            }
            return new Rect(0f, 0f, Screen.width, Screen.height);
        }

        internal static object ObjectIdentity(object instance)
        {
            if (instance is IIl2CppObjectBase il2CppObject) return il2CppObject.Pointer;
            return instance;
        }

        internal static bool SameObject(object first, object second)
        {
            if (first is IIl2CppObjectBase a && second is IIl2CppObjectBase b)
                return a.Pointer == b.Pointer;
            return ReferenceEquals(first, second);
        }

        internal static GameObject CreateGameObject(string name, params Type[] components)
        {
            var types = new Il2CppReferenceArray<Il2CppSystem.Type>(components.Length);
            for (int i = 0; i < components.Length; i++)
                types[i] = Il2CppType.From(components[i]);
            return new GameObject(name, types);
        }

        internal static void AddManagedListener(this UnityEvent unityEvent, Action callback)
        {
            unityEvent.AddListener(DelegateSupport.ConvertDelegate<UnityAction>(callback));
        }

        internal static void AddManagedListener<T>(this UnityEvent<T> unityEvent, Action<T> callback)
        {
            unityEvent.AddListener(DelegateSupport.ConvertDelegate<UnityAction<T>>(callback));
        }

        internal static T LoadTypedAsset<T>(this AssetBundle bundle, string name) where T : UnityEngine.Object
        {
            return bundle.LoadAsset(name, Il2CppType.Of<T>())?.TryCast<T>();
        }

        internal static T[] LoadTypedAssets<T>(this AssetBundle bundle) where T : UnityEngine.Object
        {
            var assets = bundle.LoadAllAssets(Il2CppType.Of<T>());
            var result = new T[assets.Length];
            for (int i = 0; i < assets.Length; i++)
                result[i] = assets[i]?.TryCast<T>();
            return result;
        }
    }
}
