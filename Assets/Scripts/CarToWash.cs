using TMPro;
using UnityEngine;

// A car that belongs to an NPC and that the player can wash for money (see NpcCustomer).
// Works out how clean the whole car is from all the DirtySurfaces on it, and shows a
// floating label above it while the player has a washing job for it.
// Put this on the car's root object.
public class CarToWash : MonoBehaviour
{
    // Where the owner stands and waits while the player washes the car (on the sidewalk next to it).
    public Transform ownerWaitSpot;

    // Text above the car, shown while the player has a job to wash it.
    public TextMeshPro label;

    DirtySurface[] surfaces;
    // How dirty each part normally gets (its DirtySurface.dirtiness as set up in the scene).
    float[] usualDirtiness;
    Transform playerHead;

    void Awake()
    {
        surfaces = GetComponentsInChildren<DirtySurface>();
        usualDirtiness = new float[surfaces.Length];
        for (int i = 0; i < surfaces.Length; i++)
            usualDirtiness[i] = surfaces[i].dirtiness;
        if (label != null)
            label.gameObject.SetActive(false);
    }

    void Start()
    {
        if (Camera.main != null)
            playerHead = Camera.main.transform;
    }

    // How clean the whole car is: 0 = as dirty as it started, 1 = spotless (and rinsed).
    // Bigger parts of the car count more than small ones.
    public float GetCleanliness()
    {
        float total = 0f;
        int pixels = 0;
        foreach (DirtySurface surface in surfaces)
        {
            total += surface.GetCleanliness() * surface.PixelCount;
            pixels += surface.PixelCount;
        }
        return pixels > 0 ? total / pixels : 0f;
    }

    // The numbers from all DirtySurfaces on the car together (see DirtySurface.Stats).
    public DirtySurface.Stats GetStats()
    {
        DirtySurface.Stats total = new DirtySurface.Stats();
        int pixels = 0;
        foreach (DirtySurface surface in surfaces)
        {
            DirtySurface.Stats s = surface.GetStats();
            int weight = surface.PixelCount;
            total.dirtRemoved += s.dirtRemoved * weight;
            total.soapy += s.soapy * weight;
            total.soaked += s.soaked * weight;
            total.wet += s.wet * weight;
            total.shiny += s.shiny * weight;
            total.waxed += s.waxed * weight;
            pixels += weight;
        }
        if (pixels > 0)
        {
            total.dirtRemoved /= pixels;
            total.soapy /= pixels;
            total.soaked /= pixels;
            total.wet /= pixels;
            total.shiny /= pixels;
            total.waxed /= pixels;
        }
        return total;
    }

    public void ShowLabel(string text)
    {
        if (label == null)
            return;
        label.gameObject.SetActive(true);
        label.text = text;
    }

    public void HideLabel()
    {
        if (label != null)
            label.gameObject.SetActive(false);
    }

    // A new day: the whole car is dirty again. level = how dirty compared to usual
    // (0.7 = a bit dirty, 1 = usual, 1.35 = really muddy; see NpcCustomer).
    public void MakeDirtyAgain(float level = 1f)
    {
        for (int i = 0; i < surfaces.Length; i++)
        {
            surfaces[i].dirtiness = usualDirtiness[i] * level;
            surfaces[i].MakeDirtyAgain();
        }
        HideLabel();
    }

    // How much of the car is polished (0..1), see DirtySurface.Stats.shiny.
    public float GetShine()
    {
        return GetStats().shiny;
    }

    // The label always turns to face the player, so it can be read from anywhere.
    void LateUpdate()
    {
        if (label != null && label.gameObject.activeSelf && playerHead != null)
            label.transform.rotation = Quaternion.LookRotation(label.transform.position - playerHead.position);
    }
}
