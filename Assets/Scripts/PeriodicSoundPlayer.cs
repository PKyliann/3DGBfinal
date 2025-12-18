using System.Collections.Generic;
using UnityEngine;

public class PeriodicSoundPlayer : MonoBehaviour
{
    [Header("Audio")]
    public AudioSource audioSource;
    public List<AudioClip> clips = new List<AudioClip>();

    [Header("Timing")]
    [Min(0.1f)] public float intervalSeconds = 3f;
    public bool playOnStart = true;
    public bool randomOrder = true;

    private int _currentIndex = 0;
    private float _nextPlayTime = 0f;
    private bool _isPlaying = false;

    private void Awake()
    {
        if (audioSource == null)
        {
            audioSource = GetComponent<AudioSource>();
        }
    }

    private void OnEnable()
    {
        if (playOnStart && clips.Count > 0)
        {
            StartPlaying();
        }
    }

    public void StartPlaying()
    {
        if (clips.Count == 0 || audioSource == null)
            return;

        _isPlaying = true;
        _nextPlayTime = Time.time + intervalSeconds;
    }

    public void StopPlaying()
    {
        _isPlaying = false;
    }

    private void Update()
    {
        if (!_isPlaying || clips.Count == 0 || audioSource == null)
            return;

        if (Time.time >= _nextPlayTime)
        {
            PlayNextClip();
            _nextPlayTime = Time.time + intervalSeconds;
        }
    }

    private void PlayNextClip()
    {
        AudioClip clipToPlay = null;

        if (randomOrder)
        {
            int index = Random.Range(0, clips.Count);
            clipToPlay = clips[index];
        }
        else
        {
            if (_currentIndex >= clips.Count)
            {
                _currentIndex = 0;
            }

            clipToPlay = clips[_currentIndex];
            _currentIndex++;
        }

        if (clipToPlay != null)
        {
            audioSource.PlayOneShot(clipToPlay);
        }
    }
}
