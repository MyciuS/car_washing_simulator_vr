using UnityEngine;

// All the game's sound effects in one place (Assets/Resources/Sound Library.asset).
// The clips are made by Tools/make_sounds.py (Assets/Audio/Effects), the car engine is Ra1ky's.
// Scripts play them with Sfx.Play(...) or keep a looping one with Sfx.Loop(...).
[CreateAssetMenu(menuName = "Car Wash/Sound Library")]
public class SoundLibrary : ScriptableObject
{
    [Header("Loops")]
    public AudioClip waterSpray;
    public AudioClip foamSpray;
    public AudioClip sprayBottle;
    public AudioClip spongeScrub;
    public AudioClip brushScrub;
    public AudioClip towelWipe;
    public AudioClip carEngine;

    [Header("One shots")]
    public AudioClip splash;
    public AudioClip click;
    public AudioClip purchase;
    public AudioClip denied;
    public AudioClip money;
    public AudioClip bite;
    public AudioClip sip;
    public AudioClip refill;
    public AudioClip empty;
    public AudioClip unlock;
    public AudioClip garageDoor;
    public AudioClip jobAccepted;

    static SoundLibrary loaded;

    public static SoundLibrary Get
    {
        get
        {
            if (loaded == null)
                loaded = Resources.Load<SoundLibrary>("Sound Library");
            return loaded;
        }
    }
}

public static class Sfx
{
    // The library, or null if it is missing (then no sounds play, nothing breaks).
    public static SoundLibrary Lib => SoundLibrary.Get;

    // Plays a sound once at a place in the world.
    public static void Play(AudioClip clip, Vector3 where, float volume = 1f, float pitch = 1f)
    {
        if (clip == null)
            return;
        GameObject go = new GameObject("Sound " + clip.name);
        go.transform.position = where;
        AudioSource source = go.AddComponent<AudioSource>();
        source.clip = clip;
        source.volume = volume;
        source.pitch = pitch;
        source.spatialBlend = 1f;
        source.minDistance = 1f;
        source.maxDistance = 30f;
        source.rolloffMode = AudioRolloffMode.Logarithmic;
        source.dopplerLevel = 0f;
        source.Play();
        Object.Destroy(go, clip.length / Mathf.Max(0.1f, pitch) + 0.2f);
    }

    // Plays a sound once near the player's head (money, buying), so it is always heard clearly.
    public static void PlayAtPlayer(AudioClip clip, float volume = 1f)
    {
        Camera head = Camera.main;
        Play(clip, head != null ? head.transform.position : Vector3.zero, volume);
    }

    // A looping sound on an object (spraying, scrubbing, an engine). Set its volume / play it from the script.
    public static AudioSource Loop(GameObject owner, AudioClip clip, float volume = 1f)
    {
        AudioSource source = owner.AddComponent<AudioSource>();
        source.clip = clip;
        source.loop = true;
        source.playOnAwake = false;
        source.spatialBlend = 1f;
        source.minDistance = 0.8f;
        source.maxDistance = 25f;
        source.rolloffMode = AudioRolloffMode.Logarithmic;
        source.dopplerLevel = 0f;
        source.volume = volume;
        return source;
    }
}
