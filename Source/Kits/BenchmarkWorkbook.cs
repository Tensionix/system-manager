using System.Globalization;
using System.IO.Compression;
using System.Xml.Linq;
using static AudionSystemManager.Kits.LocalBenchmark;

namespace AudionSystemManager.Kits;

// A portable, read-only snapshot. Text cells are always inline strings, never formulas.
internal static class BenchmarkWorkbook
{
    static readonly XNamespace X="http://schemas.openxmlformats.org/spreadsheetml/2006/main";
    static readonly XNamespace R="http://schemas.openxmlformats.org/officeDocument/2006/relationships";
    static readonly XNamespace P="http://schemas.openxmlformats.org/package/2006/relationships";
    static readonly XNamespace C="http://schemas.openxmlformats.org/package/2006/content-types";
    static XAttribute A(string key,object value)=>new(key,value);
    static XElement Rel(int id,string type,string target)=>new(P+"Relationship",A("Id","rId"+id),A("Type",R.NamespaceName+"/"+type),A("Target",target));
    static XElement Styles()
    {
        XElement Font(string rgb,int size,bool bold=false)=>new(X+"font",bold?new XElement(X+"b"):null,
            new XElement(X+"sz",A("val",size)),new XElement(X+"color",A("rgb","FF"+rgb)),new XElement(X+"name",A("val","Calibri")));
        XElement Fill(string kind,string? color=null)=>new(X+"fill",new XElement(X+"patternFill",A("patternType",kind),
            color==null?null:new XElement(X+"fgColor",A("rgb","FF"+color))));
        XElement Format(int font,int fill,int num=0)=>new(X+"xf",A("fontId",font),A("fillId",fill),A("borderId",0),
            A("xfId",0),A("numFmtId",num),A("applyFill",1),A("applyFont",1),A("applyNumberFormat",1),
            A("applyAlignment",1),new XElement(X+"alignment",A("vertical","center")));
        return new(X+"styleSheet",
            new XElement(X+"fonts",A("count",3),Font("192E45",11),Font("FFFFFF",15,true),Font("FFFFFF",11,true)),
            new XElement(X+"fills",A("count",10),Fill("none"),Fill("gray125"),Fill("solid","102C46"),Fill("solid","245B78"),
                Fill("solid","EFF6FA"),Fill("solid","DBF3E4"),Fill("solid","FCE2E1"),Fill("solid","FFEBCA"),Fill("solid","EEE3FC"),Fill("solid","E4E8EE")),
            new XElement(X+"borders",A("count",1),new XElement(X+"border")),
            new XElement(X+"cellStyleXfs",A("count",1),new XElement(X+"xf",A("numFmtId",0),A("fontId",0),A("fillId",0),A("borderId",0))),
            new XElement(X+"cellXfs",A("count",12),Format(0,0),Format(1,2),Format(2,3),Format(0,4),
                Format(0,5),Format(0,6),Format(0,7),Format(0,8),Format(0,9),Format(0,0,2),Format(0,4,2),Format(0,0,10)),
            new XElement(X+"cellStyles",A("count",1),new XElement(X+"cellStyle",A("name","Normal"),A("xfId",0),A("builtinId",0))));
    }

    static XElement Sheet(string title,string[] headers,int[] widths,IEnumerable<object?[]> rows)
    {
        string Addr(int i,int r)=>((char)('A'+i)).ToString()+r;
        var data=new XElement(X+"sheetData");
        int row=0;
        void Add(object?[] values,int height){
            int n=++row;
            var line=new XElement(X+"row",A("r",n),A("ht",height),A("customHeight",1));
            for(int i=0;i<values.Length;i++){
                var value=values[i];
                if(value==null)continue;
                int style=n<3 ? n : n%2==0?3:0;
                if(value is ValueTuple<string,int> badge){value=badge.Item1;style=badge.Item2;}
                if(value is double)style=n%2==0?10:9;
                var cell=new XElement(X+"c",A("r",Addr(i,n)),A("s",style));
                if(value is int or double or long)
                    cell.Add(new XElement(X+"v",Convert.ToString(value,CultureInfo.InvariantCulture)));
                else{
                    var s=string.Concat(value.ToString()!.EnumerateRunes().Where(r=>r.Value>=32 && r.Value is not (65534 or 65535)));
                    cell.Add(A("t","inlineStr"),new XElement(X+"is",new XElement(X+"t",s)));
                }
                line.Add(cell);
            }
            data.Add(line);
        }
        Add([title],34);
        Add(headers,25);
        foreach(var values in rows)Add(values,21);
        return new(X+"worksheet",new XElement(X+"sheetViews",new XElement(X+"sheetView",A("workbookViewId",0),A("showGridLines",0),
            new XElement(X+"pane",A("xSplit",1),A("ySplit",2),A("topLeftCell","B3"),A("activePane","bottomRight"),A("state","frozen")))),
            new XElement(X+"cols",widths.Select((w,i)=>new XElement(X+"col",A("min",i+1),A("max",i+1),A("width",w),A("customWidth",1)))),data,
            new XElement(X+"autoFilter",A("ref","A2:"+Addr(headers.Length-1,row))),
            new XElement(X+"mergeCells",A("count",1),new XElement(X+"mergeCell",A("ref","A1:F1"))));
    }

    internal static void Save(string path,IReadOnlyList<Report> reports,bool en=false)
    {
        if(reports.Count==0 || !Path.GetExtension(path).Equals(".xlsx",StringComparison.OrdinalIgnoreCase))throw new InvalidDataException("XLSX");
        var summary=new List<object?[]>();var detail=new List<object?[]>();
        for(int i=0;i<reports.Count;i++){
            var r=reports[i];
            var measured=r.Runs.Where(x=>x.Seconds>0).ToArray();
            summary.Add([i+1,r.Model,r.Suite,r.FirstCorrect,r.Correct,r.Total,r.Runs.Count(x=>x.Attempt>1),
                measured.Sum(x=>x.Seconds),measured.Average(x=>x.TokensPerSecond),measured.Average(x=>x.FirstTokenSeconds),
                r.PeakMiB,r.MinimumFreeMiB,r.Engine,r.EngineVersion,r.Gpu,r.Driver,r.Context,r.Limit,r.Effort,r.Vision,
                r.DFlashRequested?"On":"Off",r.Created.ToString("yyyy-MM-dd HH:mm zzz",CultureInfo.InvariantCulture)]);
            foreach(var m in r.Runs){
                var badge=m.Status switch{"ok"=>4,"wrong"=>5,"limit"=>6,"loop"=>7,_=>8};
                detail.Add([i+1,m.Id,m.Attempt,(Label(m.Status,en),badge),m.Seconds,m.FirstTokenSeconds,m.TokensPerSecond,m.InputTokens,
                    m.GeneratedTokens,m.ReasoningTokens,m.Limit,m.Finish,m.Score.Missing,m.Score.Extra,m.Score.UnexpectedScript?1:0,m.Answer]);
            }
        }
        var sheets=new[]{
            Sheet(en?"Local AI   /   Run comparison":"Local AI   /   Сравнение запусков",
                (en?"Run|Model|Suite|First pass|Final|Tasks|Retries|Time, s|tok/s|TTFT, s|Peak MiB|Free min MiB|Engine|Version|GPU|Driver|Context|Output cap|Effort|Vision|DFlash req.|Local time":
                "Запуск|Модель|Режим|Сразу|Итог|Задач|Повторов|Время, с|ток/с|TTFT, с|Пик, МиБ|Своб. мин., МиБ|Движок|Версия|GPU|Драйвер|Контекст|Вывод|Усилие|Vision|DFlash запрошен|Местное время").Split('|'),
                [12,44,16,15,12,12,14,15,13,13,15,21,15,17,36,14,15,16,13,13,23,30],summary),
            Sheet(en?"Local AI   /   Individual attempts":"Local AI   /   Попытки по заданиям",
                (en?"Run|Task|Attempt|Status|Time, s|TTFT, s|tok/s|Input|Generated|Reasoning|Limit|Finish|Missing|Extra|Han / FFFD|Answer (excerpt)":
                "Запуск|Задание|Попытка|Результат|Время, с|TTFT, с|ток/с|Вход|Вывод|Рассуждения|Лимит|Завершение|Пропуски|Лишние|Han / FFFD|Ответ (фрагмент)").Split('|'),
                [12,24,14,26,14,14,12,13,15,19,12,20,14,14,16,85],detail)};
        using var buffer=new MemoryStream();
        using(var z=new ZipArchive(buffer,ZipArchiveMode.Create,true)){
            void Put(string name,XElement xml){using var dst=z.CreateEntry(name).Open();xml.Save(dst,SaveOptions.DisableFormatting);}
            XElement Part(string name,string type)=>new(C+"Override",A("PartName","/xl/"+name+".xml"),A("ContentType","application/vnd.openxmlformats-officedocument.spreadsheetml."+type+"+xml"));
            Put("[Content_Types].xml",new XElement(C+"Types",new XElement(C+"Default",A("Extension","rels"),A("ContentType","application/vnd.openxmlformats-package.relationships+xml")),
                new XElement(C+"Default",A("Extension","xml"),A("ContentType","application/xml")),Part("workbook","sheet.main"),Part("styles","styles"),
                Part("worksheets/sheet1","worksheet"),Part("worksheets/sheet2","worksheet")));
            Put("_rels/.rels",new XElement(P+"Relationships",Rel(1,"officeDocument","xl/workbook.xml")));
            Put("xl/_rels/workbook.xml.rels",new XElement(P+"Relationships",Rel(1,"worksheet","worksheets/sheet1.xml"),Rel(2,"worksheet","worksheets/sheet2.xml"),Rel(3,"styles","styles.xml")));
            Put("xl/workbook.xml",new XElement(X+"workbook",new XAttribute(XNamespace.Xmlns+"r",R),
                new XElement(X+"sheets",new[]{en?"Summary":"Сводка",en?"Attempts":"Попытки"}.Select((name,i)=>
                    new XElement(X+"sheet",A("name",name),A("sheetId",i+1),new XAttribute(R+"id","rId"+(i+1)))))));
            Put("xl/styles.xml",Styles());
            for(int i=0;i<sheets.Length;i++)Put($"xl/worksheets/sheet{i+1}.xml",sheets[i]);
        }
        var temp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
        using(var file=new FileStream(temp,FileMode.CreateNew,FileAccess.Write))buffer.WriteTo(file);
        File.Move(temp,path,true);
    }
    internal static string Label(string status,bool en)=>status switch{
        "ok"=>en?"Passed":"Верно","wrong"=>en?"Incorrect":"Ошибка ответа","limit"=>en?"Output limit":"Лимит вывода",
        "loop"=>en?"Loop":"Повтор по кругу","vram"=>en?"Out of VRAM":"Не хватает VRAM",
        "blocked"=>en?"Blocked":"Предыдущий шаг","skipped"=>en?"Vision off":"Vision выключен",
        "timeout"=>en?"Timed out":"Тайм-аут",_=>en?"Server error":"Ошибка сервера"};
}
