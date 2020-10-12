using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace Toolbox
{

    public class TextLibrary
    {
        public static IEnumerable<char> GetCharsInRange(string text, int min, int max)
        {
            return text.Where(e => e >= min && e <= max);
        }

        // we need a tokenizer that tokenizes into separate words and then allows for removals

        /// <summary>
        /// Removes a set of symbols (don't use with words since it doesn't respect whole word boundaries)
        /// </summary>
        /// <param name="text"></param>
        /// <param name="set"></param>
        /// <param name="replacement"></param>
        /// <param name="casesensitive"></param>
        /// <returns></returns>
        public static string ReplaceWith(string text, IEnumerable<string> set, string replacement, bool casesensitive = false)
        {
            //var final = set.Select(s => new { len = s.Length, txt = s }).OrderByDescending(s => s.len).Select(s => Regex.Replace(s.txt, @"(?<sym>[\^\\])", @"\${sym}", RegexOptions.IgnoreCase);
            var pattern = string.Join("|", set.Select(s => new { len = s.Length, txt = s }).OrderByDescending(s => s.len).Select(s => Regex.Replace(s.txt, @"(?<sym>[\^\[\.\$\{\*\(\\\+\)\|\?\<\>])", @"\${sym}", RegexOptions.IgnoreCase)));

            text = Regex.Replace(text, pattern, replacement, casesensitive ? RegexOptions.None : RegexOptions.IgnoreCase);

            return text;
        }


        /// <summary>
        /// Convert text number strings to integer numbers. Credit to stackoverflow for the main algorithm.
        /// Will return null if unable to convert
        /// </summary>
        public static int? WordNumberToInt(string number)
        {
            int? finalNumber = null;
            bool error = false;

            number = number.Trim();
            if (number.StartsWith("a ")) number = $"one {number.Substring(2)}";

            // define arrays of keywords to translate text words to integer positions
            // in the arrays. Thus, ordering of words in the array is important.
            string[] ones = {
              "one", "two", "three", "four", "five", "six",
              "seven", "eight", "nine", "a"
            };
            
            string[] teens = {
              "eleven", "twelve", "thirteen", "fourteen", "fifteen",
              "sixteen", "seventeen", "eighteen", "nineteen"
            };
            
            string[] tens = {
              "ten", "twenty", "thirty", "forty", "fifty", "sixty",
              "seventy", "eighty", "ninety"
            };
            
            var bigscales = new Dictionary<string, int>() {
              {"hundred", 100}, {"hundreds", 100}, {"thousand", 1000},
              {"million", 1000000}, {"billion", 1000000000},
            };

            string[] minusWords = { "minus", "negative" };
            var splitchars = new char[] { ' ', '-', ',' };

            // flip all words to lowercase for proper matching
            var lowercase = number.ToLower();
            var inputwords = lowercase.Split(splitchars, StringSplitOptions.RemoveEmptyEntries);

            // initalize loop variables and flags
            int result = 0;
            int currentResult = 0;
            int bigMultiplierValue = 1;
            bool bigMultiplierIsActive = false;
            bool minusFlag = false;

            foreach (string curword in inputwords)
            {
                // input words are either bigMultipler words or little words
                //
                if (bigscales.ContainsKey(curword))
                {
                    bigMultiplierValue *= bigscales[curword];
                    bigMultiplierIsActive = true;
                }

                else
                {
                    // multiply the current result by the previous word bigMultiplier
                    // and disable the big multiplier until next time
                    if (bigMultiplierIsActive)
                    {
                        result += currentResult * bigMultiplierValue;
                        currentResult = 0;
                        bigMultiplierValue = 1; // reset the multiplier value
                        bigMultiplierIsActive = false; // turn it off until next time
                    }

                    // translate the incoming text word to an integer
                    int n;
                    if ((n = Array.IndexOf(ones, curword) + 1) > 0)
                    {
                        currentResult += n;
                    }
                    else if ((n = Array.IndexOf(teens, curword) + 1) > 0)
                    {
                        currentResult += n + 10;
                    }
                    else if ((n = Array.IndexOf(tens, curword) + 1) > 0)
                    {
                        currentResult += n * 10;
                    }
                    // allow for negative words (like "minus") 
                    else if (minusWords.Contains(curword))
                    {
                        minusFlag = true;
                    }
                    // allow for phrases like "zero 500" hours military time
                    else if (curword == "zero")
                    {
                        continue;
                    }
                    // allow for text digits too, like "100 and 5"
                    else if (int.TryParse(curword, out int tmp))
                    {
                        currentResult += tmp;
                    }
                    else if (curword != "and")
                    {
                        error = true;
                        break;

                    }
                }
            }

            if (!error)
            {
                var final = result + currentResult * bigMultiplierValue;
                if (minusFlag) final *= -1;
                finalNumber = final;
            }

            return finalNumber;
        }

    }
}
