using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Toolbox
{
    public static class MathLibrary
    {
		static readonly Random Rnd;
		
		static MathLibrary()
		{
			Rnd = new Random();
		}

		public static double Random { get { lock (Rnd) { return Rnd.NextDouble(); } } }

		public static float LerpList(float t, params float[] arr)
        {
            if (t <= 0f) return arr[0];
            else if (t >= 1f) return arr[arr.Length - 1];
            var numsegs = arr.Length - 1;
            var index1 = (int)Math.Floor(t * numsegs);
            var v1 = arr[index1];
            var v2 = arr[index1 + 1];
            var interval = 1f / numsegs;
            var t2 = t - (index1 * interval);
            var lerp = t2 / interval;
            float retvalue = v1 + lerp * (v2 - v1);
            //Console.WriteLine($"Lerping from values {v1} to {v2} gives value of {retvalue}");
            return retvalue;
        }


		public static float Distance(PointF p1, PointF p2)
		{
			return (float)Math.Sqrt(Math.Pow(p2.X - p1.X, 2) + Math.Pow(p2.Y - p1.Y, 2));
		}

		public static float Slope(PointF p1, PointF p2)
		{
			return (p2.Y - p1.Y) / Math.Max(float.Epsilon, p2.X - p1.X);
		}

		/// <summary>
		/// Lerp position t on line that extends from p1 to p2
		/// </summary>
		/// <param name="t">0.0 to 1.0</param>
		/// <param name="p1"></param>
		/// <param name="p2"></param>
		/// <returns></returns>
		public static PointF LerpOnLine(float t, PointF p1, PointF p2)
		{
			float width = p2.X - p1.X;
			float x = p1.X + (t * width);
			float slope = Slope(p1, p2);
			float y = (slope * (x - p1.X)) + p1.Y;

			return new PointF(x, y);
		}

		public static PointF LerpQuadraticBezier(float t, PointF p1, PointF p2, PointF p3)
		{
			// let us compute the X, Y position given T

			// compute p_a on line1 (p1, p2) - do this by x = t * line1_width, then solve for y.
			// compute p_b on line2 (p2, p3)

			var p_a = LerpOnLine(t, p1, p2);
			var p_b = LerpOnLine(t, p2, p3);
			var p_c = LerpOnLine(t, p_a, p_b);

			return p_c;
		}

		
	}
}
