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
        internal static object ObjectIdentity(object value) => value;
        internal static bool SameObject(object left, object right) => ReferenceEquals(left, right);
    }
}
