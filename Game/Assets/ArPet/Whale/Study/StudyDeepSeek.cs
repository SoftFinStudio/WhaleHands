// SPDX-License-Identifier: LicenseRef-MITNC-1.0
using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Text;
using System.Threading;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace ArPet.Whale {
    // A single provider and only its server-side search tools. This type has
    // no local tool dispatcher, Unity objects, credential storage or file I/O.
    internal sealed class StudyDeepSeek {
        internal sealed class Answer {
            public string text="",error="",sources="";
            public bool searched;
        }

        const string Endpoint="https://api.deepseek.com/chat/completions";
        const string Search="deepseek_web_search",ReadLink="deepseek_read_url";
        const int MaxTurns=8,HistoryLimit=512*1024,ResponseLimit=4*1024*1024;
        static readonly Encoding Utf8=new UTF8Encoding(false,true);
        readonly object gate=new object();
        readonly Queue<JArray> history=new Queue<JArray>();
        int revision,historySize;

        internal void Clear(){
            lock(gate){revision++;history.Clear();historySize=0;}
        }

        static JObject Message(string role,string text) =>
            new JObject { ["role"]=role, ["content"]=text };

        JObject Payload(string persona,string user,bool allowWeb,out int snapshot){
            var messages=new JArray();
            if(!string.IsNullOrWhiteSpace(persona))messages.Add(Message("system",persona));
            lock(gate){
                snapshot=revision;
                foreach(var turn in history){
                    messages.Add(turn[0].DeepClone());
                    messages.Add(turn[1].DeepClone());
                }
            }
            messages.Add(Message("user",user));
            var body=new JObject {
                ["model"]="deepseek-flash",["stream"]=true,["max_tokens"]=1024,
                ["thinking"]=new JObject { ["type"]="disabled" },["messages"]=messages
            };
            if(allowWeb)body["tools"]=new JArray(
                new JObject { ["type"]=Search },new JObject { ["type"]=ReadLink });
            return body;
        }

        static HttpWebRequest Request(string key,int length){
            var r=(HttpWebRequest)WebRequest.Create(Endpoint);
            r.Method="POST";
            r.AllowAutoRedirect=false;
            r.KeepAlive=false;
            r.ContentType="application/json; charset=utf-8";
            r.Accept="text/event-stream";
            r.ContentLength=length;
            r.Timeout=60000;
            r.ReadWriteTimeout=60000;
            r.Headers[HttpRequestHeader.Authorization]="Bearer "+key;
            return r;
        }

        static string Problem(int status){
            switch(status){
                case 400:case 422:return "DeepSeek 没能处理这条消息。换个说法，或清空对话后再试。";
                case 401:case 403:return "DeepSeek 拒绝了访问，请检查 API Key 和账号权限。";
                case 402:return "DeepSeek 账户余额不足。";
                case 413:return "这轮对话太长了，清空对话后再试。";
                case 429:return "DeepSeek 请求太频繁，稍等一会儿再试。";
                default:return status>=500?"DeepSeek 正忙，稍后再试。":"暂时连不上 DeepSeek，请检查网络。";
            }
        }

        // Invoked on a worker thread. onSearch must only signal the main thread.
        internal Answer Reply(string apiKey,string persona,string user,bool allowWeb,
                              Action onSearch,CancellationToken cancel){
            var state=new Turn(allowWeb,onSearch);
            string key=(apiKey??"").Trim();
            if(key.Length==0)return state.Fail("请先填写自己的 DeepSeek API Key。");
            if(key.Length>512||Array.Exists(key.ToCharArray(),c=>c<'!'||c>'~'))
                return state.Fail("请检查 DeepSeek API Key 格式。");
            if(string.IsNullOrWhiteSpace(user))return state.Fail("我没听清，再说一遍好吗？");
            using var stop=CancellationTokenSource.CreateLinkedTokenSource(cancel);
            stop.CancelAfter(95000);
            try{
                stop.Token.ThrowIfCancellationRequested();
                string body=Payload(persona,user,allowWeb,out int snapshot).ToString(Formatting.None);
                if(key.Length>=12&&body.Contains(key))return state.Fail("请勿在消息或角色卡中填写 API Key。");
                byte[] bytes=Utf8.GetBytes(body);
                var req=Request(key,bytes.Length);
                using var abort=stop.Token.Register(req.Abort);
                using(var dst=req.GetRequestStream())dst.Write(bytes,0,bytes.Length);
                using var response=(HttpWebResponse)req.GetResponse();
                if(response.StatusCode!=HttpStatusCode.OK)return state.Fail(Problem((int)response.StatusCode));
                using var reader=new StreamReader(response.GetResponseStream(),Utf8,false,4096);
                state.Read(reader,stop.Token);
                stop.Token.ThrowIfCancellationRequested();
                return Commit(state,user,snapshot,key);
            }catch(WebException e){
                using var r=e.Response as HttpWebResponse;
                if(!stop.IsCancellationRequested&&e.Status!=WebExceptionStatus.Timeout)
                    return state.Fail(Problem(r==null?0:(int)r.StatusCode));
            }catch(Exception){
                // Never surface a response body, request headers or a raw exception.
                if(!stop.IsCancellationRequested)return state.Fail("刚才的回答没接完整，请再试一次。");
            }
            return state.Fail(cancel.IsCancellationRequested?"已停止这次对话。":"等得有点久，稍后再试吧。");
        }

        Answer Commit(Turn state,string user,int snapshot,string key){
            Answer result=state.Finish();
            if(result.error.Length>0)return result;
            JObject reply=Message("assistant",result.text);
            // Preserve the provider's opaque read-link signatures, not raw page text.
            if(state.calls!=null&&state.calls.Count>0)reply["server_tool_calls"]=state.calls;
            var pair=new JArray(Message("user",user),reply);
            string data=pair.ToString(Formatting.None);
            if(key.Length>=12&&(data.Contains(key)||result.sources.Contains(key)))
                return state.Fail("收到异常的回答，请换个话题。");
            lock(gate){
                if(snapshot!=revision)return state.Fail("对话已重置。");
                history.Enqueue(pair);
                historySize+=data.Length;
                while(history.Count>MaxTurns||historySize>HistoryLimit)
                    historySize-=history.Dequeue().ToString(Formatting.None).Length;
            }
            return result;
        }

        sealed class Turn {
            readonly Action signal;
            readonly bool web;
            readonly StringBuilder content=new StringBuilder();
            readonly Answer result=new Answer();
            readonly List<JObject> evidence=new List<JObject>();
            JArray citations;
            internal JArray calls;
            string finish;
            bool receivedEnd,failed,completed;

            internal Turn(bool allow,Action callback){web=allow;signal=callback;}
            internal Answer Fail(string error){
                result.text=result.sources="";
                result.error=error;
                return result;
            }

            void Searched(){
                if(!web)throw new InvalidDataException();
                if(result.searched)return;
                result.searched=true;
                signal?.Invoke();
            }

            void Observe(JObject call){
                if(call==null)return;
                string type=(string)call["type"];
                if(type!=Search&&type!=ReadLink)return;
                Searched();
                if((string)call["status"]=="failed"){failed=true;return;}
                if((string)call["status"]=="completed")completed=true;
                if(call["page"] is JObject page)evidence.Add(page);
                if(call["sources"] is JArray list)
                    foreach(var item in list)if(item is JObject source)evidence.Add(source);
            }

            void Chunk(string data){
                if(data.Trim()=="[DONE]"){receivedEnd=true;return;}
                // Keep source timestamps and every server_tool_calls field as delivered.
                using var json=new JsonTextReader(new StringReader(data)){DateParseHandling=DateParseHandling.None,MaxDepth=40};
                JObject chunk=JObject.Load(json);
                if(chunk["error"] is JObject)throw new InvalidDataException();
                if(!(chunk["choices"] is JArray choices)||choices.Count==0)return; // usage
                if(!(choices[0] is JObject choice))throw new InvalidDataException();
                if(choice["server_tool_event"] is JObject ev){
                    string action=(string)ev["type"];
                    if(action=="call_started"||action=="call_completed"){
                        // Only these two server tools were declared in this request.
                        if(action=="call_started")Searched();
                        Observe(ev["call"] as JObject);
                    }
                }
                if(choice["delta"] is JObject delta){
                    if(delta["content"]?.Type==JTokenType.String)content.Append((string)delta["content"]);
                    if(delta["annotations"] is JArray notes)citations=notes;
                    if(delta["server_tool_calls"] is JArray steps){
                        calls=steps;
                        foreach(var step in steps)if(step["calls"] is JArray list)
                            foreach(var call in list)Observe(call as JObject);
                    }
                }
                if(choice["finish_reason"]?.Type==JTokenType.String)finish=(string)choice["finish_reason"];
            }

            internal void Read(TextReader input,CancellationToken cancel){
                var data=new StringBuilder();
                int total=0;
                while(!receivedEnd){
                    cancel.ThrowIfCancellationRequested();
                    string line=input.ReadLine();
                    if(line==null){if(data.Length>0)Chunk(data.ToString());break;}
                    if((total+=line.Length+1)>ResponseLimit)throw new InvalidDataException();
                    if(line.Length==0){
                        if(data.Length>0){Chunk(data.ToString());data.Clear();}
                    }else if(line.StartsWith("data:",StringComparison.Ordinal)){
                        if(data.Length>0)data.Append('\n');
                        data.Append(line.Substring(5).TrimStart());
                    }
                }
            }

            string Sources(){
                var seen=new HashSet<string>(StringComparer.Ordinal);
                var lines=new List<string>();
                void Add(JObject item){
                    if(item==null||lines.Count>=6)return;
                    string url=(string)item["url"];
                    if(string.IsNullOrEmpty(url)||url.Length>1024||url.IndexOfAny(new[]{'\r','\n','\t'})>=0||
                       !Uri.TryCreate(url,UriKind.Absolute,out var uri)||(uri.Scheme!="https"&&uri.Scheme!="http")||
                       !string.IsNullOrEmpty(uri.UserInfo)||string.IsNullOrEmpty(uri.Host)||!seen.Add(url))return;
                    string label=((string)item["title"]??"").Replace('\r',' ').Replace('\n',' ').Trim();
                    if(label.Length==0||label==url)label=uri.Host;
                    if(label.Length>50)label=label.Substring(0,char.IsHighSurrogate(label[49])?49:50)+"…";
                    lines.Add(label+"\n"+url);
                }
                if(citations!=null)foreach(var note in citations)Add(note["url_citation"] as JObject);
                if(lines.Count==0)foreach(var item in evidence)Add(item);
                return string.Join("\n",lines);
            }

            internal Answer Finish(){
                if(finish=="content_filter")return Fail("DeepSeek 没有返回这条回答，换个话题吧。");
                if(!receivedEnd||(finish!="stop"&&finish!="length"))
                    return Fail("刚才的回答没接完整，请再试一次。");
                if(failed&&!completed)return Fail("这次没能查到资料，等会儿再试吧。");
                result.text=content.ToString().Trim();
                if(result.text.Length==0)return Fail("没收到回答，请再试一次。");
                if(finish=="length")result.text+="…";
                result.sources=Sources();
                return result;
            }
        }
    }
}
