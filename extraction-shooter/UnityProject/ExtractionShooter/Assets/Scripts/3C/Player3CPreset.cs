using UnityEngine;

[CreateAssetMenu(menuName = "Gourmet Abyss/Player 3C Preset")]
public sealed class Player3CPreset : ScriptableObject
{
    public PlayerMovementTuning movement = new PlayerMovementTuning();
    public PlayerMeleeTuning melee = new PlayerMeleeTuning();
    public PlayerCameraTuning cameraTuning = new PlayerCameraTuning();
    public PlayerFrameSet frames;
}
