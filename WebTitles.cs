using System;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

// One bounded, anonymous lookup on an explicit URL paste. Never crawl a note,
// load subresources, use the browser profile, or run scripts from the page.
internal static class WebTitles {
    static readonly SemaphoreSlim slots=new SemaphoreSlim(3);
    static readonly Regex titleElement=new Regex(@"<title\b[^>]*>(.*?)</title\s*>",
        RegexOptions.IgnoreCase|RegexOptions.Singleline,TimeSpan.FromMilliseconds(100));
    static readonly Regex sensitive=new Regex(@"(^|[/?&;#._=-])(password|passwd|reset|logout|signout|unsubscribe|auth|access_token|key|token|signature|sig|secret|code|api_key|ticket|session|invite|confirm|verify)([/?&;#._=-]|$)",
        RegexOptions.IgnoreCase|RegexOptions.CultureInvariant,TimeSpan.FromMilliseconds(60));
    internal static bool CanRead(Uri uri) {
        if(uri==null || !uri.IsAbsoluteUri || (uri.Scheme!="http" && uri.Scheme!="https") ||
           !uri.IsDefaultPort || uri.UserInfo.Length!=0 || uri.IsLoopback ||
           uri.HostNameType!=UriHostNameType.Dns || uri.AbsoluteUri.Length>4096)return false;
        string host=uri.DnsSafeHost.TrimEnd('.').ToLowerInvariant();
        if(host.IndexOf('.')<1)return false;
        foreach(var suffix in new[]{".local",".localhost",".internal",".lan",".home",".arpa",".test",".invalid",".onion",".corp"})
            if(host.EndsWith(suffix,StringComparison.Ordinal))return false;
        try {return !sensitive.IsMatch(Uri.UnescapeDataString(uri.PathAndQuery));}
        catch(RegexMatchTimeoutException){return false;}
    }

    internal static bool PublicAddress(IPAddress ip) {
        if(ip.IsIPv4MappedToIPv6)ip=ip.MapToIPv4();
        var a=ip.GetAddressBytes();
        if(ip.AddressFamily==AddressFamily.InterNetworkV6)
            return (a[0]&0xe0)==0x20 && !(a[0]==0x20 && a[1]==2) &&
                !(a[0]==0x20 && a[1]==1 && (a[2]==0 || (a[2]==13 && a[3]==184)));
        return a[0]!=0 && a[0]!=10 && a[0]!=127 && a[0]<224 &&
            !(a[0]==100 && a[1]>=64 && a[1]<=127) &&
            !(a[0]==169 && a[1]==254) &&
            !(a[0]==172 && a[1]>=16 && a[1]<=31) &&
            !(a[0]==192 && (a[1]==168 || a[1]==0)) &&
            !(a[0]==198 && (a[1]==18 || a[1]==19 || (a[1]==51 && a[2]==100))) &&
            !(a[0]==203 && a[1]==0 && a[2]==113);
    }

    internal static string Parse(string html) {
        var m=titleElement.Match(html);
        if(!m.Success)return null;
        string text=WebUtility.HtmlDecode(m.Groups[1].Value);
        text=Regex.Replace(text,@"[\x00-\x20\u007f-\u009f\u202a-\u202e\u2066-\u2069\s]+"," ").Trim();
        if(text.Length==0 || text.Contains("\uFFFD") ||
           Regex.IsMatch(text,@"^(Just a moment|Checking your browser|Access denied|Attention required|Forbidden|Please wait|403 Forbidden|Sign in to continue)",RegexOptions.IgnoreCase))
            return null;
        if(text.Length<=160)return text;
        return text.Substring(0,char.IsHighSurrogate(text[158])?158:159).TrimEnd()+"…";
    }
    static string ReadHead(HttpWebResponse response) {
        string type=response.ContentType??"";
        if(!type.StartsWith("text/html",StringComparison.OrdinalIgnoreCase) &&
           !type.StartsWith("application/xhtml+xml",StringComparison.OrdinalIgnoreCase))return null;
        var charset=Regex.Match(type,@"charset\s*=\s*[""']?([\w.-]+)",RegexOptions.IgnoreCase);
        var enc=charset.Success ? Encoding.GetEncoding(charset.Groups[1].Value) : Encoding.UTF8;
        using(var reader=new StreamReader(response.GetResponseStream(),enc,true,2048)) {
            var block=new char[2048];
            var head=new StringBuilder();
            while(head.Length<65536) {
                int n=reader.Read(block,0,block.Length);
                if(n==0)break;
                head.Append(block,0,n);
                string html=head.ToString();
                if(html.IndexOf("</title",StringComparison.OrdinalIgnoreCase)>=0 ||
                   html.IndexOf("</head",StringComparison.OrdinalIgnoreCase)>=0)return Parse(html);
            }
        }
        return null;
    }

    static string Fetch(Uri uri,CancellationToken stop) {
        if(ServicePointManager.SecurityProtocol!=0)
            ServicePointManager.SecurityProtocol|=SecurityProtocolType.Tls12;
        for(int hop=0;hop<=3;hop++) {
            if(stop.IsCancellationRequested || !CanRead(uri))return null;
            var addresses=Dns.GetHostAddresses(uri.DnsSafeHost);
            if(addresses.Length==0 || !Array.TrueForAll(addresses,PublicAddress) || stop.IsCancellationRequested)return null;
            var request=WebRequest.CreateHttp(uri);
            request.AllowAutoRedirect=false;
            request.UseDefaultCredentials=false;
            request.Proxy=null;
            request.KeepAlive=false;
            request.ServicePoint.BindIPEndPointDelegate=delegate(ServicePoint service,IPEndPoint endpoint,int retry) {
                if(!PublicAddress(endpoint.Address))throw new WebException("Local address blocked");
                return null;
            };
            request.AutomaticDecompression=DecompressionMethods.GZip|DecompressionMethods.Deflate;
            request.Timeout=4800;request.ReadWriteTimeout=3000;
            request.UserAgent="CornerNote/1.0 (link title preview)";
            request.Accept="text/html, application/xhtml+xml";
            using(stop.Register(request.Abort))
            using(var response=(HttpWebResponse)request.GetResponse()) {
                int code=(int)response.StatusCode;
                if(code==200)return ReadHead(response);
                Uri next;
                if(code<300 || code>=400 || !Uri.TryCreate(uri,response.Headers["Location"],out next) ||
                   (uri.Scheme=="https" && next.Scheme!="https"))return null;
                uri=next;
            }
        }
        return null;
    }
    internal static async Task<string> Lookup(Uri uri) {
        if(!slots.Wait(0))return null;
        try {
            using(var timeout=new CancellationTokenSource(5500)) {
                return await Task.Run(()=>Fetch(uri,timeout.Token)).ConfigureAwait(false);
            }
        } catch(WebException ex) { if(ex.Response!=null)ex.Response.Close(); }
          catch(SocketException) {} catch(IOException) {} catch(InvalidOperationException) {}
          catch(ArgumentException) {} catch(NotSupportedException) {} catch(FormatException) {}
          catch(RegexMatchTimeoutException) {} catch(OperationCanceledException) {}
          catch(System.Security.SecurityException) {}
        finally {slots.Release();}
        return null;
    }
}
