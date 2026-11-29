using System;

namespace Sinuca.Core
{
    /// <summary>Vetor 2D em double, no plano da mesa (X = largura, Y = comprimento; o D fica em Y negativo).</summary>
    public readonly struct V2 : IEquatable<V2>
    {
        public readonly double X, Y;
        public V2(double x, double y) { X = x; Y = y; }

        public static readonly V2 Zero = new V2(0, 0);
        public static V2 operator +(V2 a, V2 b) => new V2(a.X + b.X, a.Y + b.Y);
        public static V2 operator -(V2 a, V2 b) => new V2(a.X - b.X, a.Y - b.Y);
        public static V2 operator -(V2 a) => new V2(-a.X, -a.Y);
        public static V2 operator *(V2 a, double s) => new V2(a.X * s, a.Y * s);
        public static V2 operator *(double s, V2 a) => new V2(a.X * s, a.Y * s);
        public static V2 operator /(V2 a, double s) => new V2(a.X / s, a.Y / s);

        public double Dot(V2 b) => X * b.X + Y * b.Y;
        public double Cross(V2 b) => X * b.Y - Y * b.X;
        public double Len => Math.Sqrt(X * X + Y * Y);
        public double Len2 => X * X + Y * Y;
        public V2 Norm { get { var l = Len; return l > 1e-15 ? this / l : Zero; } }
        /// <summary>Perpendicular à esquerda (gira 90° no sentido anti-horário).</summary>
        public V2 Perp => new V2(-Y, X);
        public static V2 Angulo(double rad) => new V2(Math.Cos(rad), Math.Sin(rad));
        public double Ang => Math.Atan2(Y, X);
        public V2 Girar(double rad) { var c = Math.Cos(rad); var s = Math.Sin(rad); return new V2(X * c - Y * s, X * s + Y * c); }
        public V3 ComZ(double z) => new V3(X, Y, z);

        public bool Equals(V2 o) => X == o.X && Y == o.Y;
        public override bool Equals(object obj) => obj is V2 o && Equals(o);
        public override int GetHashCode() => X.GetHashCode() * 397 ^ Y.GetHashCode();
        public override string ToString() => $"({X:0.####}, {Y:0.####})";
    }

    /// <summary>Vetor 3D em double. Z para cima (normal do pano).</summary>
    public readonly struct V3
    {
        public readonly double X, Y, Z;
        public V3(double x, double y, double z) { X = x; Y = y; Z = z; }

        public static readonly V3 Zero = new V3(0, 0, 0);
        public static readonly V3 Up = new V3(0, 0, 1);
        public static V3 operator +(V3 a, V3 b) => new V3(a.X + b.X, a.Y + b.Y, a.Z + b.Z);
        public static V3 operator -(V3 a, V3 b) => new V3(a.X - b.X, a.Y - b.Y, a.Z - b.Z);
        public static V3 operator -(V3 a) => new V3(-a.X, -a.Y, -a.Z);
        public static V3 operator *(V3 a, double s) => new V3(a.X * s, a.Y * s, a.Z * s);
        public static V3 operator *(double s, V3 a) => new V3(a.X * s, a.Y * s, a.Z * s);
        public static V3 operator /(V3 a, double s) => new V3(a.X / s, a.Y / s, a.Z / s);

        public double Dot(V3 b) => X * b.X + Y * b.Y + Z * b.Z;
        public V3 Cross(V3 b) => new V3(Y * b.Z - Z * b.Y, Z * b.X - X * b.Z, X * b.Y - Y * b.X);
        public double Len => Math.Sqrt(X * X + Y * Y + Z * Z);
        public V3 Norm { get { var l = Len; return l > 1e-15 ? this / l : Zero; } }
        public V2 XY => new V2(X, Y);
        public override string ToString() => $"({X:0.####}, {Y:0.####}, {Z:0.####})";
    }
}
