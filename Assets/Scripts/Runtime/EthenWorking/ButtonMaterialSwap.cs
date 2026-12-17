using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

public class ButtonMaterialSwap : MonoBehaviour
{
    [SerializeField] private List<Image> buttonImages;
    [SerializeField] private Material unselectedButtonMaterial;
    [SerializeField] private Material selectedButtonMaterial;
    [SerializeField] private Material highlightedButtonMaterial;

    public void UnselectAllButtons()
    {
        for (int i = 0; i < buttonImages.Count; i++)
        {
            buttonImages[i].material = unselectedButtonMaterial;
        }
    }

    public void SelectButton(int index)
    {
        UnselectAllButtons();
        buttonImages[index].material = selectedButtonMaterial;
    }
}
