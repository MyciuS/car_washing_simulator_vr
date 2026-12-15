using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Filtering;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

// Something for sale in the shop. Grabbing it buys it: the price is taken from the player's money
// and the item is theirs to use. Without enough money it can't be picked up (it stays on the shelf
// and a red "Need $.." pops up). After it is bought, a new one appears on the shelf.
// A bought tool or soap goes straight to the player's desk (the garage workbench once the garage is
// owned); food stays in the hand, to eat it there.
// Until it is bought, sockets (like the gun's nozzle socket) ignore it, so walking past the shelf
// with a gun doesn't snap an unpaid nozzle onto it.
// Put this on the item, next to its XR Grab Interactable.
public class ShopItem : MonoBehaviour, IXRSelectFilter, IXRHoverFilter
{
    public string itemName = "Item";
    public int price = 10;
    // The price tag on the shelf in front of the item (its text is filled in automatically).
    public TextMeshPro priceTag;
    // A new one appears on the shelf this many seconds after this one is bought (-1 = sold only once).
    public float restockSeconds = 2f;
    // Runs once this item is bought (for example the garage key unlocks the garage).
    public UnityEngine.Events.UnityEvent onBought = new UnityEngine.Events.UnityEvent();
    // Bought, it goes to the player's desk (see SaveGame.PutOnStorageDesk). Off for things that aren't
    // kept there (the garage key); food is never sent.
    public bool sendToDesk = true;

    // True once the player has paid for this one.
    public bool IsBought { get; private set; }

    XRBaseInteractable interactable;
    Rigidbody body;
    PlayerStats stats;
    Vector3 shelfPosition;
    Quaternion shelfRotation;
    Transform shelfParent;
    bool shelfKinematic;
    bool shelfGravity;

    void Awake()
    {
        interactable = GetComponent<XRBaseInteractable>();
        interactable.selectEntered.AddListener(OnGrabbed);
        interactable.selectFilters.Add(this);
        interactable.hoverFilters.Add(this);
        body = GetComponent<Rigidbody>();
        shelfPosition = transform.position;
        shelfRotation = transform.rotation;
        shelfParent = transform.parent;
        if (body != null)
        {
            shelfKinematic = body.isKinematic;
            shelfGravity = body.useGravity;
        }
    }

    void Start()
    {
        stats = FindAnyObjectByType<PlayerStats>();
        if (priceTag != null)
            priceTag.text = TagText();
    }

    // Makes this one the player's without paying (an item restored from a saved game).
    public void MarkOwned()
    {
        IsBought = true;
    }

    public string TagText()
    {
        return "<size=55%>" + itemName + "</size>\n<b>$" + price + "</b>";
    }

    // The filters: while the item is still for sale, only hands may hover or grab it, not sockets.
    // While a bought one is on its way to the desk, nothing may (not the other hand, not the gun's socket).
    public bool canProcess => isActiveAndEnabled && (!IsBought || sending);

    public bool Process(IXRSelectInteractor interactor, IXRSelectInteractable target)
    {
        return !sending && !(interactor is XRSocketInteractor);
    }

    public bool Process(IXRHoverInteractor interactor, IXRHoverInteractable target)
    {
        return !sending && !(interactor is XRSocketInteractor);
    }

    void OnGrabbed(SelectEnterEventArgs args)
    {
        if (IsBought)
            return;

        // Only a hand can buy it (not, for example, the gun's nozzle socket when it's knocked against it).
        if (args.interactorObject is XRSocketInteractor)
        {
            StartCoroutine(PutBack(args.interactorObject));
            return;
        }

        if (stats == null || !stats.TrySpend(price))
        {
            ShopPopup.Show(transform.position, "Need $" + price, ShopPopup.Red);
            if (Sfx.Lib != null)
                Sfx.Play(Sfx.Lib.denied, transform.position, 0.8f);
            StartCoroutine(PutBack(args.interactorObject));
            return;
        }

        IsBought = true;
        bool toDesk = sendToDesk && GetComponent<Food>() == null;
        ShopPopup.Show(transform.position, itemName + "\n-$" + price, ShopPopup.Green);
        if (Sfx.Lib != null)
            Sfx.Play(Sfx.Lib.purchase, transform.position, 0.9f);
        Progression.Bought(itemName);
        if (restockSeconds >= 0f)
            Restock();
        onBought.Invoke();
        if (toDesk)
            StartCoroutine(SendToDesk());
    }

    // True while a bought item is on its way out of the hand to the desk (see the filters).
    bool sending;

    // Out of the hand and onto the player's desk.
    IEnumerator SendToDesk()
    {
        sending = true;
        Vector3 boughtAt = transform.position;
        // (Letting go during the grab itself confuses the interaction manager, so wait a frame.)
        yield return null;
        if (interactable.isSelected)
            interactable.interactionManager.CancelInteractableSelection((IXRSelectInteractable)interactable);
        yield return null;
        sending = false;
        // Something still holds it after all: leave it there.
        if (interactable.isSelected)
            yield break;
        // Back to how it stood on the shelf, then onto the desk like the things from a saved game.
        transform.rotation = shelfRotation;
        if (body != null)
        {
            body.isKinematic = shelfKinematic;
            body.useGravity = shelfGravity;
        }
        // (No desk with room: it just drops here, in front of the shop.)
        if (!SaveGame.PutOnStorageDesk(gameObject))
            yield break;
        ShopPopup.Show(boughtAt + Vector3.down * 0.15f, "<size=70%>Sent to your desk</size>", ShopPopup.Green);
        if (Sfx.Lib != null)
            Sfx.Play(Sfx.Lib.click, transform.position, 0.6f);
    }

    // Not bought: let go of it and put it back where it was on the shelf.
    IEnumerator PutBack(IXRSelectInteractor interactor)
    {
        // (Letting go during the grab itself confuses the interaction manager, so wait a frame.)
        yield return null;
        if (interactable.isSelected)
            interactable.interactionManager.SelectExit(interactor, (IXRSelectInteractable)interactable);
        yield return null;
        transform.SetPositionAndRotation(shelfPosition, shelfRotation);
        if (body != null)
        {
            body.isKinematic = shelfKinematic;
            body.useGravity = shelfGravity;
            if (!body.isKinematic)
            {
                body.linearVelocity = Vector3.zero;
                body.angularVelocity = Vector3.zero;
            }
        }
    }

    // A fresh copy goes back on the shelf after a short while.
    void Restock()
    {
        GameObject copy = Instantiate(gameObject, shelfPosition, shelfRotation, shelfParent);
        copy.name = name;
        // The copy was made from the held item: give it the shelf's physics back.
        Rigidbody copyBody = copy.GetComponent<Rigidbody>();
        if (copyBody != null)
        {
            copyBody.isKinematic = shelfKinematic;
            copyBody.useGravity = shelfGravity;
        }
        copy.SetActive(false);
        Restocker.Instance.StartCoroutine(ShowLater(copy, restockSeconds));
    }

    static IEnumerator ShowLater(GameObject copy, float seconds)
    {
        yield return new WaitForSeconds(seconds);
        if (copy != null)
            copy.SetActive(true);
    }

    // Runs the restock timers (an item can be used up or thrown away before its copy appears).
    class Restocker : MonoBehaviour
    {
        static Restocker instance;

        public static Restocker Instance
        {
            get
            {
                if (instance == null)
                    instance = new GameObject("Shop Restocker").AddComponent<Restocker>();
                return instance;
            }
        }
    }
}
