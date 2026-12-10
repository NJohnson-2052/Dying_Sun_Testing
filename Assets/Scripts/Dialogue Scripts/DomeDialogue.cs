using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public class DomeDialogue : MonoBehaviour
{
    public Dialogue dialogue;

    public static bool DialogueDone = false;

    void Start()
    {
        
    }

    public void TriggerDialogue()
    {
        DialogueManager.Instance.StartDialogue(dialogue);
    }

    private void OnTriggerEnter(Collider collision)
    {
        if (collision.tag == "Player")
        {
            if (!DialogueDone)
            {
                TriggerDialogue();
                Debug.Log("Some Bullshit");
                DialogueDone = true;
            }
            
        }
    }
}
