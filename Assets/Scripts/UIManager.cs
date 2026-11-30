using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;

public class UIManager : MonoBehaviour
{
    public TextMeshProUGUI BioCount;
    public TextMeshProUGUI RationsCount;
    public TextMeshProUGUI ScrapCount;
    // Start is called before the first frame update
    void Start()
    {
        BioCount.SetText("0");
        RationsCount.SetText("0");
        ScrapCount.SetText("0");

    }

    // Update is called once per frame
    void Update()
    {
        
    }
}
