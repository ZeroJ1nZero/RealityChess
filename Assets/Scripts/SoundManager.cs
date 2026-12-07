using UnityEngine;

/// <summary>
/// 효과음을 코드로 합성해 재생한다 (외부 오디오 파일 없음).
/// 볼륨은 게임 설정에서 조절하고 PlayerPrefs에 저장된다.
/// </summary>
public class SoundManager : MonoBehaviour
{
    const string VolumeKey = "RealityChess.Volume";

    [Range(0f, 1f)] public float volume = 0.8f;

    AudioSource source;
    AudioClip click, select, move, hit, kill, win;
    System.Random rng = new System.Random(7);

    void Awake()
    {
        source = gameObject.AddComponent<AudioSource>();
        source.playOnAwake = false;

        click = Make("click", 0.06f, t => Sine(1200f, t) * Env(t, 60f) * 0.3f);
        select = Make("select", 0.12f, t => Sine(880f, t) * Env(t, 30f) * 0.35f);
        move = Make("move", 0.2f, t => (Sine(Mathf.Lerp(150f, 90f, t / 0.2f), t) + Noise() * 0.15f) * Env(t, 18f) * 0.6f);
        hit = Make("hit", 0.25f, t => (Noise() * 0.6f + Sine(220f, t) * 0.5f) * Env(t, 22f) * 0.55f);
        kill = Make("kill", 0.45f, t => Square(Mathf.Lerp(600f, 110f, t / 0.45f), t) * Env(t, 6f) * 0.3f);
        win = Make("win", 0.7f, t =>
        {
            float[] notes = { 523.25f, 659.25f, 783.99f, 1046.5f };
            int i = Mathf.Min(3, (int)(t / 0.15f));
            return Sine(notes[i], t) * Env(t - i * 0.15f, 8f) * 0.35f;
        });

        SetVolume(PlayerPrefs.GetFloat(VolumeKey, volume));
    }

    public void SetVolume(float v)
    {
        volume = Mathf.Clamp01(v);
        AudioListener.volume = volume;
        PlayerPrefs.SetFloat(VolumeKey, volume);
        PlayerPrefs.Save();
    }

    public void PlayClick() => Play(click);
    public void PlaySelect() => Play(select);
    public void PlayMove() => Play(move);
    public void PlayHit() => Play(hit);
    public void PlayKill() => Play(kill);
    public void PlayWin() => Play(win);

    void Play(AudioClip c) { if (c != null && source != null) source.PlayOneShot(c); }

    // ---------- 합성 ----------

    static float Sine(float f, float t) => Mathf.Sin(2f * Mathf.PI * f * t);
    static float Square(float f, float t) => Mathf.Sign(Sine(f, t)) * 0.6f + Sine(f, t) * 0.4f;
    static float Env(float t, float decay) => t < 0f ? 0f : Mathf.Exp(-t * decay) * Mathf.Clamp01(t * 400f);
    float Noise() => (float)(rng.NextDouble() * 2.0 - 1.0);

    static AudioClip Make(string name, float duration, System.Func<float, float> f)
    {
        const int rate = 44100;
        int n = Mathf.CeilToInt(rate * duration);
        var data = new float[n];
        for (int i = 0; i < n; i++) data[i] = Mathf.Clamp(f(i / (float)rate), -1f, 1f);
        var clip = AudioClip.Create(name, n, 1, rate, false);
        clip.SetData(data, 0);
        return clip;
    }
}
