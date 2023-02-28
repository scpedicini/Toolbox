using System;
using System.Collections.Generic;
using System.Data;
using System.Globalization;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace Toolbox
{
    public static class Extensions
    {
        private static Random _Random = new Random();

        public static T PickOne<T>(this ICollection<T> coll)
        {
            return coll.ElementAt(_Random.Next(coll.Count));
        }

        public static ICollection<T> PickSeveral<T>(this ICollection<T> coll, int total)
        {
            return new List<int>(Enumerable.Range(0, coll.Count)).OrderBy(i => _Random.NextDouble()).Take(total).Select(i => coll.ElementAt(i)).ToList();
        }

        public static bool InsensitiveContains(this string text, string match)
        {
            return CultureInfo.InvariantCulture.CompareInfo.IndexOf(text, match, CompareOptions.IgnoreCase) >= 0;
        }

        public static DataTable NewTable(this DataTable dt, IEnumerable<DataRow> rows)
        {
            var dt2 = dt.Clone();
            foreach (var r in rows)
                dt2.ImportRow(r);
            return dt2;
        }

        public static bool AllCaps(this string inputString)
        {
            return Regex.IsMatch(inputString, @"^[A-Z\W]+$");
        }

        /// <summary>
        /// Capitalize string
        /// </summary>
        /// <param name="s"></param>
        /// <returns></returns>
        public static string Capitalize(this string s, bool allWords)
        {
            return !string.IsNullOrWhiteSpace(s) ? allWords ? string.Join(" ", s.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries).Select(x => x.Trim()).Select(x => x.Trim().First().ToString().ToUpperInvariant() + string.Join(string.Empty, x.Trim().Skip(1)).ToLowerInvariant())) :
                    s.Trim().First().ToString().ToUpperInvariant() + string.Join(string.Empty, s.Trim().Skip(1)).ToLowerInvariant() : s != null ? s.Trim() : s;
        }


        public static string SanitizeAsDosArgument(this string x)
        {
            x = Regex.Replace(x, "(?!^|.$)\"", "\"\"\""); // this should fix our triplicate issue


            if (x.Is(">") || x.Is(">>") || x.Is("<") || x.Is("<<"))
                return x;
            if (x.IsSurroundedBy("\""))
                return x;
            else if (x.ContainsAny(true, "<> \"".Select(c => c.ToString()).ToArray()))
                return x.Surround("\"");
            else
                return x;
        }

        public static bool ContainsAny(this string x, bool ignoreCase, params string[] set)
        {
            return x.Any(c => set.Contains(c.ToString(), ignoreCase ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal));
        }


        public static string Surround(this string x, string block) { return string.Concat(block, x, block); }

        public static bool IsSurroundedBy(this string x, string token) { return x.StartsWith(token) && x.EndsWith(token); }

        public static int CountWords(this string s)
        {
            return s != null ? Regex.Matches(s, @"(?!'.*')\b[@\w']+\b", RegexOptions.IgnoreCase).Count : 0;
            //s.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries).Length : 0;
        }

        /// <summary>
        /// Returns string up to a maximum length
        /// </summary>
        /// <param name="s"></param>
        /// <param name="length"></param>
        /// <returns></returns>
        public static string Cap(this string s, int length)
        {
            return s?.Substring(0, Math.Min(length, s.Length));
        }

        /// <summary>
        /// Case-insensitive comparison
        /// </summary>
        /// <param name="x"></param>
        /// <param name="val"></param>
        /// <returns></returns>
        public static bool Is(this string x, string val)
        {
            x = x ?? string.Empty;
            val = val ?? string.Empty;

            return x.Trim().Equals(val.Trim(), StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>
        /// Checks if string s is included in a collection (case-insensitive)
        /// </summary>
        /// <param name="s"></param>
        /// <param name="array"></param>
        /// <returns></returns>
        public static bool BelongsTo(this string s, params string[] array)
        {
            return s != null && array != null && array.Count() > 0 ? array.Contains(s, StringComparer.OrdinalIgnoreCase) : false;

        }

       

        public static bool IsWeekend(this DateTime x) { return x.DayOfWeek == DayOfWeek.Saturday || x.DayOfWeek == DayOfWeek.Sunday; }
        public static bool IsWeekday(this DateTime x) { return !x.IsWeekend(); }
        public static bool OnSameDay(this DateTime x, DateTime y) { return new DateTime(x.Year, x.Month, x.Day) == new DateTime(y.Year, y.Month, y.Day); }
        public static DateTime FirstOfTheMonth(this DateTime x)
        {
            return new DateTime(x.Year, x.Month, 1, 0, 0, 0, 0, x.Kind);

        }

        /// <summary>
        /// Returns the end of the day, 11:59 for passed in DateTime
        /// </summary>
        /// <param name="x"></param>
        /// <returns></returns>
        public static DateTime EndOfDay(this DateTime x)
        {
            return x.Date.AddDays(1).AddTicks(-1);

        }

        public static int ToInteger(this string x, int defaultVal = 0)
        {
            int ret;
            if (!int.TryParse(x, out ret)) ret = defaultVal;
            return ret;
        }

        public static bool IsEmpty(this string x) { return string.IsNullOrWhiteSpace(x); }

        public static bool NullCompare(this string x, string y, bool caseSensitive = true)
        {
            return (string.IsNullOrWhiteSpace(x) && string.IsNullOrWhiteSpace(y)) ? true : (x == null) || (y == null) ? false : x.Equals(y, caseSensitive ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase);

        }

        public static bool OlderThan(this DateTime x, int days)
        {
            return x.AddDays(days) < DateTime.Now;

        }

        public static bool AsOldAs(this DateTime x, int days)
        {
            return x.AddDays(days) <= DateTime.Now;

        }

        public static bool Within(this double x, double lower, double upper)
        {
            return x >= lower && x <= upper;

        }

        public static bool Within(this short x, short lower, short upper)
        {
            return x >= lower && x <= upper;

        }

        public static bool Within(this int x, int lower, int upper)
        {
            return x >= lower && x <= upper;

        }

        public static bool Within(this DateTime x, DateTime lower, DateTime upper)
        {
            return x >= lower && x <= upper;

        }

        public static double Average(this IEnumerable<double> list)
        {
            return list.Sum() / list.Count();

        }

        public static IEnumerable<T> Repeat<T>(this T value, int times)
        {
            var list = new List<T>();
            for (int i = 0; i < times; i++) { list.Add(value); }
            return list;
        }

        /// <summary>
        /// Extension method to return stored value or null if it does not exist. (SCP)
        /// </summary>
        /// <typeparam name="K"></typeparam>
        /// <typeparam name="T"></typeparam>
        /// <param name="dict"></param>
        /// <param name="key"></param>
        /// <returns></returns>
        public static T GetNull<K, T>(this Dictionary<K, T> dict, K key)
        {
            return dict != null && dict.ContainsKey(key) ? dict[key] : default(T);

        }

       
        

        public static double Cap(this double d, double min, double max)
        {
            return double.IsNaN(d) ? 0d : Math.Max(min, Math.Min(d, max));

        }

        public static int Cap(this int i, int min, int max)
        {
            return Math.Max(min, Math.Min(i, max));

        }

        public static void Increment<T>(this Dictionary<T, int> dict, T value)
        {
            if (dict.ContainsKey(value)) dict[value] = dict[value] + 1;
            else dict[value] = 1;
        }
        

      

        public static IEnumerable<DataRow> Within<T>(this DataRowCollection rows, string col, T lower, T upper)
        {
            return rows.Cast<DataRow>().Where(dr => ((dynamic)(T)dr[col]) >= lower && ((dynamic)(T)dr[col]) <= upper);

        }

        public static int WordCount(this String str)
        {
            return Regex.Matches(str, @"\b[\w\-'@]+\b", RegexOptions.IgnoreCase).Count;


        }


    }
}
