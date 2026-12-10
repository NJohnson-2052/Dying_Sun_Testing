using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public class Dialogue2Trigger : MonoBehaviour
{
    // Drag the first Dialogue Trigger in here. If it is empty (for example after a prefab was rebuilt),
    // the script finds one in the scene by itself.
    [SerializeField] private DialogueTrigger Dialogue1;

    public Dialogue dialogue;

    public bool DialogueDone = false;

    void Start()
    {
        if (Dialogue1 == null) Dialogue1 = FindObjectOfType<DialogueTrigger>();
    }

    public void TriggerDialogue()
    {
        if (DialogueManager.Instance != null) DialogueManager.Instance.StartDialogue(dialogue);
    }

    private void OnTriggerEnter(Collider collision)
    {
        if (collision.tag == "Player")
        {
            if (Dialogue1 != null && Dialogue1.firstDialogue == true && !DialogueDone)
            {
                TriggerDialogue();
                DialogueDone = true;
            }
        }
    }
}