namespace ChibiRig;

/// <summary>
/// 2D 아핀 변환. 점은 열벡터, p' = M · p. (A * B) 는 "B 를 먼저, 그다음 A".
/// x' = A·x + C·y + Tx, y' = B·x + D·y + Ty. 좌표는 x 오른쪽, y 아래.
/// </summary>
public readonly record struct Affine2(float A, float B, float C, float D, float Tx, float Ty)
{
    public static readonly Affine2 Identity = new(1, 0, 0, 1, 0, 0);

    public static Affine2 Translation(float x, float y) => new(1, 0, 0, 1, x, y);

    public static Affine2 Scaling(float sx, float sy) => new(sx, 0, 0, sy, 0, 0);

    /// <summary>도(°). y 가 아래라서 화면에서 시계 방향이 +.</summary>
    public static Affine2 Rotation(float degrees)
    {
        double r = degrees * Math.PI / 180.0;
        float cos = (float)Math.Cos(r), sin = (float)Math.Sin(r);
        return new(cos, sin, -sin, cos, 0, 0);
    }

    public static Affine2 operator *(Affine2 m, Affine2 n) => new(
        m.A * n.A + m.C * n.B,
        m.B * n.A + m.D * n.B,
        m.A * n.C + m.C * n.D,
        m.B * n.C + m.D * n.D,
        m.A * n.Tx + m.C * n.Ty + m.Tx,
        m.B * n.Tx + m.D * n.Ty + m.Ty);

    public (float X, float Y) Apply(float x, float y) => (A * x + C * y + Tx, B * x + D * y + Ty);
}
