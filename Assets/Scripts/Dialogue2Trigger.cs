using System.Collections;
using System.Collections.Generic;
using System.Threading;
using UnityEngine;

public class Dialogue2Trigger : MonoBehaviour
{
    [SerializeField] private DialogueTrigger Dialogue1;
    
    public Dialogue dialogue;

    // void Start()
    // {
    //     Dialogue1 = 
    // }

    public void TriggerDialogue()
    {
        DialogueManager.Instance.StartDialogue(dialogue);
    }

    private void OnTriggerEnter(Collider collision)
    {
        if (collision.tag == "Player")
        {
            if (Dialogue1.firstDialogue == true)
            {
                Thread.Sleep(1500);
                TriggerDialogue();
                Debug.Log("Some Bullshit");
            }
            
        }
    }
}
