// SPDX-License-Identifier: LicenseRef-MITNC-1.0
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.RegularExpressions;

namespace ArPet.Whale {
    internal static class StudyReplyPages {
        // The cap controls reading time. The caller checks actual line heights
        // in the current font and window. Never replace unseen text with dots.
        internal static List<string> Split(string raw, Func<string,bool> fits) {
            var pages=new List<string>();
            string text=Regex.Replace(raw??"", @"\s+", m=>m.Value.IndexOfAny(new[]{'\r','\n'})>=0?"\n":" ").Trim();
            if(text.Length==0)return pages;
            string display=text.Replace('\n',' ');
            var pos=Boundaries(text);
            int count=pos.Count-1;
            if(count<=66 && fits(display)){pages.Add(display);return pages;}
            for(int start=0;start<count;){
                string Page(int end)=>display.Substring(pos[start],pos[end]-pos[start]).TrimEnd();
                int max=start,units=0;
                while(max<count && max-start<100) {
                    units+=text[pos[max]]<128?1:2;
                    if(units>112)break;
                    max++;
                }
                if(!fits(Page(max))){
                    int lo=start+1,hi=max-1;
                    while(lo<hi){
                        int mid=(lo+hi+1)/2;
                        if(fits(Page(mid)))lo=mid;else hi=mid-1;
                    }
                    max=lo;
                }
                int cut=max;
                if(max<count) {
                    int best=int.MinValue;
                    for(int i=max;i>start;i--) {
                        char a=text[pos[i]-1],b=text[pos[i]];
                        if(char.IsWhiteSpace(a))continue;
                        int rank=BreakRank(text,pos[i],a,b);
                        int score=rank*100+i-max;
                        // Prefer whole phrases, but avoid a very short page.
                        if((i-start)*5<(max-start)*2)score-=650;
                        if((count-i)*4<max-start)score-=180;
                        if(score<=best || (i!=max&&!fits(Page(i))))continue;
                        best=score;cut=i;
                    }
                }
                pages.Add(Page(cut));
                start=cut;
                while(start<count && char.IsWhiteSpace(text[pos[start]]))start++;
            }
            return pages;
        }

        static int BreakRank(string text,int at,char a,char b) {
            if(b=='\n')return 6;
            const string close="）》」』”’】)]";
            if(close.IndexOf(b)>=0 || "。，、！？；：,.!?;:…".IndexOf(b)>=0 ||
               "《（「『“‘【([".IndexOf(a)>=0)return -9;
            while(at>1 && close.IndexOf(a)>=0)a=text[--at-1];
            if("。！？!?…".IndexOf(a)>=0 || (a=='.'&&b==' '))return 5;
            if("；;，、：".IndexOf(a)>=0 || (b==' '&&(a==','||a==':')))return 3;
            if(b==' ')return 2;
            return a<128 && b<128 ? -1:0;
        }

        // Older Mono includes combining marks but treats emoji joiners,
        // modifiers and the two halves of a flag as separate text elements.
        internal static List<int> Boundaries(string text) {
            var result=new List<int>();
            int flags=0;
            foreach(int i in StringInfo.ParseCombiningCharacters(text)){
                int code=char.IsSurrogatePair(text,i)?char.ConvertToUtf32(text,i):text[i];
                flags=code>=0x1f1e6 && code<=0x1f1ff ? flags+1:0;
                if(i>0 && (text[i-1]=='\u200d' || code==0x200d || code==0xfe0f ||
                   code>=0x1f3fb && code<=0x1f3ff || flags>0 && flags%2==0))continue;
                result.Add(i);
            }
            result.Add(text.Length);
            return result;
        }
    }
}
