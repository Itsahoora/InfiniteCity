using System;

namespace InfiniteCity.MathX;

public static class MathUtil
{
    public static double ClampD(double v, double lo, double hi) => v < lo ? lo : (v > hi ? hi : v);
    public static float ClampF(float v, float lo, float hi) => v < lo ? lo : (v > hi ? hi : v);

    public static double SmoothStepD(double e0, double e1, double x)
    {
        double t = ClampD((x - e0) / (e1 - e0), 0.0, 1.0);
        return t * t * (3.0 - 2.0 * t);
    }

    public static double LerpD(double a, double b, double t) => a + (b - a) * t;

    public static int ChebyshevDistance(long ax, long ay, long bx, long by)
    {
        long dx = Math.Abs(ax - bx), dy = Math.Abs(ay - by);
        return (int)(dx > dy ? dx : dy);
    }
}
