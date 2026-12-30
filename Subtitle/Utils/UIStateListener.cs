using EFT.UI;
using UnityEngine;

namespace Subtitle
{
    public class UIStateListener : MonoBehaviour
    {
        public UIStateListener(System.IntPtr pointer) : base(pointer) { }
        private EftBattleUIScreen _screen;

        private void OnEnable()
        {
            _screen = GetComponent<EftBattleUIScreen>();
            Plugin.Instance?.TryAttachToBattleUIScreen(_screen);
        }

        private void OnDisable() => Plugin.Instance?.SuspendBattleSubtitle(_screen);
    }
}
