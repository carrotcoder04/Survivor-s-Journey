using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Localizations.Components
{
    public class LocalizedTMPText : LocalizedTextBase
    {
        [field: SerializeField] public TMP_Text Text { get; private set; }
        public override MaskableGraphic Graphic => Text;
        protected override void SetText(string text)
        {
            if (Text != null) Text.text = text;
        }
    }
}