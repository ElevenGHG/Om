using UnityEngine;

public class Offen : MonoBehaviour
{
    private Collider OffenRange;
     
   
   private void OnTriggerEnter(Collider other)
   {
      if(other.CompareTag("Player"))
    {
        Inventory inventory = other.GetComponent<Inventory>();
        inventory.MinusCoal(1); 
        

    }  
   }
   

   
    void Start()
    {
        OffenRange = GetComponentInChildren<Collider>();
    }

    // Update is called once per frame
    void Update()
    {
        
    }
}
