using UnityEngine;

[CreateAssetMenu(menuName = "Gourmet Abyss/Player Frame Set")]
public sealed class PlayerFrameSet : ScriptableObject
{
    [Min(1)] public float framesPerSecond = 9f;
    [Tooltip("0 沿用原 FPS；待机和行走可分别调整。")]
    [Min(0f)] public float idleFramesPerSecond, walkFramesPerSecond;
    public bool scaleWalkWithSpeed;
    [Min(0.1f)] public float referenceMoveSpeed = 8f;
    [Range(0f, 0.4f)] public float directionHysteresis = 0.1f;

    public float PlaybackFps(bool moving, float speed)
    {
        float fps = moving ? walkFramesPerSecond : idleFramesPerSecond;
        if (fps <= 0f) fps = framesPerSecond;
        return ResolveFps(fps, moving, speed, scaleWalkWithSpeed, referenceMoveSpeed);
    }
    public static float ResolveFps(float fps, bool moving, float speed, bool scaleWithSpeed, float referenceSpeed)
        => Mathf.Max(1f, fps) * (moving && scaleWithSpeed
            ? Mathf.Clamp(speed / Mathf.Max(0.1f, referenceSpeed), 0f, 3f) : 1f);
    public Sprite[] idleFront, idleBack, idleSide;
    public Sprite[] walkFront, walkBack, walkSide;
    public Sprite[] attack1 = new Sprite[0], attack2 = new Sprite[0], attack3 = new Sprite[0], death = new Sprite[0];
    [Tooltip("源侧面图朝屏幕右侧；左右复用同一套帧")]
    public bool sideFacesRight = true;
    [Tooltip("攻击源图朝屏幕右侧；独立于移动侧面朝向，左右复用同一套攻击帧。")]
    public bool attackFacesRight = true;
    [Tooltip("统一角色画布显示高度（原图像素）；0保持原尺寸比例。仅调整视觉子节点，不改原图、PPU或碰撞。")]
    [Min(0f)] public float referenceCanvasHeight;

    public float CanvasScale(Sprite sprite) => referenceCanvasHeight > 0f && sprite != null && sprite.rect.height > 0f
        ? referenceCanvasHeight / sprite.rect.height : 1f;

    public Sprite[] Locomotion(int direction, bool moving)
    {
        Sprite[] frames = moving
            ? (direction == 0 ? walkFront : direction == 1 ? walkBack : walkSide)
            : (direction == 0 ? idleFront : direction == 1 ? idleBack : idleSide);
        if (frames != null && frames.Length > 0) return frames;
        return direction == 0 ? idleFront : direction == 1 ? idleBack : idleSide;
    }

    public Sprite[] Attack(int step) => step == 0 ? attack1 : step == 1 ? attack2 : attack3;
}
