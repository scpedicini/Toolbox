using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Text;

namespace Toolbox
{
    public class NetworkLibrary
    {

        public static string Get(string url)
        {
            var request = (HttpWebRequest)WebRequest.Create(url);
            request.Referer = "http://google.com";
            request.Accept = "text/html, application/xhtml+xml, */*";
            request.UserAgent = "Mozilla/5.0 (Windows NT 6.1; WOW64; Trident/7.0; rv:11.0) like Gecko";

            string rettext = null;
            using (var resp = request.GetResponse())
            using (var stream = new StreamReader(resp.GetResponseStream()))
            {
                rettext = stream.ReadToEnd();
                stream.Close();
                resp.Close();
            }

            return rettext;
        }

        /// <summary>
        /// 
        /// </summary>
        /// <param name="url"></param>
        /// <param name="postQueryString"></param>
        /// <returns>Raw return data (usually html)</returns>
        public static string Post(string url, string postQueryString)
        {
            string retdata = null;

            HttpWebRequest request = (HttpWebRequest)WebRequest.Create(url);
            request.Method = "POST";

            byte[] data = Encoding.UTF8.GetBytes(postQueryString);

            // x-www-form-urlencoded means the data is encoded as a query string
            // could be application/json
            request.ContentType = "application/x-www-form-urlencoded";
            request.Accept = "application/json";
            request.ContentLength = data.Length;

            using (Stream requestStream = request.GetRequestStream())
            {
                requestStream.Write(data, 0, data.Length);
            }

            try
            {
                string html = string.Empty;
                using (WebResponse response = request.GetResponse())
                using (StreamReader stream = new StreamReader(response.GetResponseStream()))
                {
                    retdata = stream.ReadToEnd();
                }
            }
            catch (WebException ex)
            {
                // Handle error
                throw ex;
            }

            return retdata;
        }

    }
}
