using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public class TileDialogueNormal : MonoBehaviour
{

    public static bool TileDialogueDone = false;
    public bool HasFinished = false;

    private BoxCollider collider;

    public Dialogue dialogue;

    void Start()
    {
        collider = GetComponent<BoxCollider>();
    }

    private IEnumerator DelaySeconds()
    {
        yield return new WaitForSeconds(2);
        HasFinished = true;
        collider.enabled = false;
        collider.enabled =  true;
    }


    public void TriggerDialogue()
    {
        DialogueManager.Instance.StartDialogue(dialogue);
    }

    private void OnTriggerEnter(Collider collision)
    {
        if (collision.tag == "Player")
        {
            if (!TileDialogueDone)
            {
                TriggerDialogue();
                Debug.Log("Some Bullshit");
                TileDialogueDone = true;
            }
        }
    }

    void Update()
    {
        if (DialogueManager.Instance.lines.Count == 0 && TileDialogueDone)
            {
                StartCoroutine(DelaySeconds());
            }
    }


}
