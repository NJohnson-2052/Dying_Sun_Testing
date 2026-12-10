using System.Collections;
using System.Collections.Generic;
using System.Threading;
using UnityEngine;

public class Dialogue2Trigger : MonoBehaviour
{
    [SerializeField] private DialogueTrigger Dialogue1;
    
    public Dialogue dialogue;

    public bool DialogueDone = false;

    public void TriggerDialogue()
    {
        DialogueManager.Instance.StartDialogue(dialogue);
    }

    private void OnTriggerEnter(Collider collision)
    {
        if (collision.tag == "Player")
        {
            if (Dialogue1.firstDialogue == true && !DialogueDone)
            {
                TriggerDialogue();
                Debug.Log("Some Bullshit");
                DialogueDone = true;
            }
            
        }
    }
}
