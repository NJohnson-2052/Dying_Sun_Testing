using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public class TileDialogueScrap : MonoBehaviour
{
    // [SerializeField] private TileDialogueNormal Dialogue1;
    
    private TileDialogueNormal TileNormal;
    public Dialogue dialogue;

    public static bool DialogueDone = false;

    void Start()
    {
        TileNormal = GetComponent<TileDialogueNormal>();
    }

    public void TriggerDialogue()
    {
        DialogueManager.Instance.StartDialogue(dialogue);
    }

    private void OnTriggerEnter(Collider collision)
    {
        if (collision.tag == "Player")
        {
            if (TileNormal.HasFinished == true && !DialogueDone)
            {
                TriggerDialogue();
                Debug.Log("Some Bullshit");
                DialogueDone = true;
            }
            
        }
    }
}
