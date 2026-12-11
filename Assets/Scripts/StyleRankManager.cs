using UnityEngine;

public class StyleRankManager : MonoBehaviour
{
    [SerializeField] private float decayPerSecond = 8f;
    [SerializeField] private float decayDelay = 2.5f;
    [SerializeField] private float freshSourcePoints = 22f;
    [SerializeField] private float repeatSourcePoints = 4f;
    [SerializeField] private float pointsPerRank = 40f;

    public StyleRank CurrentRank { get; private set; } = StyleRank.D;
    public float CurrentScore { get; private set; }
    public DamageSourceType? LastSource { get; private set; }

    private float lastHitTime;

    // Thesis FP-07: higher style rank increases move speed and shortens spell cooldowns
    public float MoveSpeedMultiplier => 1f + (int)CurrentRank * 0.05f;
    public float SpellCooldownMultiplier => Mathf.Max(0.6f, 1f - (int)CurrentRank * 0.07f);

    private void Update()
    {
        if (CurrentScore <= 0f) return;
        if (Time.time - lastHitTime < decayDelay) return;

        CurrentScore = Mathf.Max(0f, CurrentScore - decayPerSecond * Time.deltaTime);
        RecalculateRank();
    }

    public void RegisterHit(DamageSourceType source, bool isExecution = false)
    {
        bool isFresh = !LastSource.HasValue || LastSource.Value != source;
        float gain = isFresh ? freshSourcePoints : repeatSourcePoints;
        if (isExecution) gain *= 1.5f;

        LastSource = source;
        lastHitTime = Time.time;
        CurrentScore = Mathf.Min(pointsPerRank * 6f, CurrentScore + gain);
        RecalculateRank();
    }

    public void RegisterPlayerDamaged()
    {
        CurrentScore = Mathf.Max(0f, CurrentScore - pointsPerRank * 1.25f);
        RecalculateRank();
    }

    public void ResetStyle()
    {
        CurrentScore = 0f;
        LastSource = null;
        CurrentRank = StyleRank.D;
    }

    private void RecalculateRank()
    {
        int idx = Mathf.Clamp(Mathf.FloorToInt(CurrentScore / pointsPerRank), 0, (int)StyleRank.P);
        CurrentRank = (StyleRank)idx;
    }
}
