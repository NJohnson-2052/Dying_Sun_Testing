using System.Collections.Generic;
using UnityEngine;


[System.Serializable]
public class DialogueCharacter
{
    public string name;
    public Sprite icon;


    [Header("Voice")]
    [Tooltip("Short talking sounds, one is picked at random as the text types. Empty = use the Dialogue Manager's default blips.")]
    public AudioClip[] voiceBlips;
    [Range(0.5f, 2f)] public float pitch = 1f;
    [Range(0f, 0.5f)] public float pitchVariation = 0.1f;
    [Range(0f, 1f)] public float volume = 1f;
}

[System.Serializable]
public class DialogueLine
{

    public DialogueCharacter character;
    [TextArea(3, 10)]
    public string line;
}

[System.Serializable]
public class Dialogue
{
    public List<DialogueLine> dialogueLines = new List<DialogueLine>();
}


public class DialogueTrigger : MonoBehaviour
{

    public bool firstDialogue = false;

    public Dialogue dialogue;

    public void TriggerDialogue()
    {
        DialogueManager.Instance.StartDialogue(dialogue);
        firstDialogue = true;
    }

    private void OnTriggerStay(Collider collision)
    {
        if (collision.tag == "Player" && !firstDialogue)
        {
            TriggerDialogue();
            Debug.Log("Some Bullshit");
        }
    }
    
}