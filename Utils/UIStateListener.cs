using EFT.UI;
using UnityEngine;

namespace Subtitle
{
    public class UIStateListener : MonoBehaviour
    {
#if GAME_IL2CPP
        public UIStateListener(System.IntPtr pointer) : base(pointer) { }
#endif
        private EftBattleUIScreen _screen;

        private void OnEnable()
        {
            _screen = GetComponent<EftBattleUIScreen>();
            Plugin.Instance?.TryAttachToBattleUIScreen(_screen);
        }

        private void OnDisable() => Plugin.Instance?.SuspendBattleSubtitle(_screen);
    }
}
