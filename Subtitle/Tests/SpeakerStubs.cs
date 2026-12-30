namespace Il2CppInterop.Runtime.InteropTypes
{
    public interface IIl2CppObjectBase { System.IntPtr Pointer { get; } }
    public class Il2CppObjectBase : IIl2CppObjectBase
    {
        public System.IntPtr Pointer { get; set; }
        public T TryCast<T>() where T : class => this as T;
    }
}

namespace EFT
{
    public interface IPlayer { }
    public class GameWorld { }
    public class Player : IPlayer { public object Speaker; }
}

namespace Subtitle.Utils
{
    internal static class UnityCompat
    {
        internal static bool SameObject(object left, object right) => ReferenceEquals(left, right);
    }
}
