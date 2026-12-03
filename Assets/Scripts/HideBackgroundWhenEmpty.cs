using TMPro;
using UnityEngine;
using UnityEngine.UI;

// Put on the pill object. Shows the pill image only while its text has something in it.
public class HideBackgroundWhenEmpty : MonoBehaviour
{
    public TMP_Text label;      // the TMP text inside the pill
    public Image background;    // the pill's own Image

    void LateUpdate() { background.enabled = !string.IsNullOrEmpty(label.text); }
}