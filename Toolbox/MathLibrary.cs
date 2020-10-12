using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Toolbox
{
    public static class MathLibrary
    {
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
    }
}
