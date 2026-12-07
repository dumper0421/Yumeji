using System.Collections.Generic;
using UnityEngine;

[CreateAssetMenu(menuName = "Dialogue/DialogueLoader")]
public class DialogueLoader : ScriptableObject
{
    public Dictionary<string, Dialogue> LoadDialogues(string DialogueName)
    {
        var asset = Resources.Load<TextAsset>($"Dialogues/{DialogueName}");
        if (asset == null) return null;

        var wrapper = JsonUtility.FromJson<DialogueArrayWrapper>(
            "{\"dialogues\":" + asset.text + "}"
        );
        // 번역 시트(Resources/Localization/Dialogues)가 있으면 표시용 번역을 붙인다. (원문은 그대로)
        DialogueLocalization.Apply(DialogueName, wrapper.dialogues);

        var map = new Dictionary<string, Dialogue>();
        foreach (var dlg in wrapper.dialogues)
            map[dlg.id] = dlg;
        return map;
    }

    [System.Serializable]
    private class DialogueArrayWrapper { public Dialogue[] dialogues; }
}
