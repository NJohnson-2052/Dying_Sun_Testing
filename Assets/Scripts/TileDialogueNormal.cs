using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public class TileDialogueNormal : MonoBehaviour
{

    public Dialogue dialogue;

    public void TriggerDialogue()
    {
        DialogueManager.Instance.StartDialogue(dialogue);
    }

    private void OnTriggerEnter(Collider collision)
    {
        if (collision.tag == "Player")
        {

            TriggerDialogue();
            Debug.Log("Some Bullshit");
            
        }
    }
}
