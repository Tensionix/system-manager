using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace AudionSystemManager.Kits;

internal static partial class LocalBenchmark
{
    internal sealed record Test(string Id,string Prompt,string Expected,string Kind="json",int Step=0);
    static Stream Resource(string name)=>typeof(LocalBenchmark).Assembly.GetManifestResourceStream("Bench."+name)!;
    static readonly Lazy<string> Image=new(()=>{
        using var stream=Resource("card");
        using var bytes=new MemoryStream();
        stream.CopyTo(bytes);
        return "data:image/png;base64,"+Convert.ToBase64String(bytes.ToArray());
    });

    internal static Test[] Cases(string suite,int context,int limit)
    {
        if(suite=="quick")return Documents.Select((d,i)=>new Test("doc-"+(i+1),Instructions+d.Input,d.Expected,"document")).ToArray();
        if(suite=="smoke")return [new("sum","Return only 715 + 327 as an integer.","1042","text")];
        if(suite=="extended")
        {
            // Different records avoid long runs of identical tokens. Record actual prompt usage from the server.
            int rows=Math.Clamp((context-limit-1024)/20,32,6200);
            var prompt=new StringBuilder("Дай номера накладных с отметкой KEEP в порядке появления. Верни только массив JSON из чисел.\n");
            var expected=new List<int>();
            for(int i=0;i<rows;i++){
                var keep=i==Math.Min(17,rows/4) || i==rows/2 || i==rows-12;
                int id=100000+(i*7919)%899999;
                if(keep)expected.Add(id);
                prompt.Append(id).Append(keep ? " KEEP ":" OK ").Append(i*71%971).Append(" kg / ").Append(i%109).Append('\n');
            }
            return [
                new("patch-read","Исправь две ошибки Python. Нужен максимум чтения 250001 байт и отказ только свыше 250000. Дано: data = f.read()\nif len(data) >= 250000: raise ValueError(). Верни JSON с ключами read и test. Значения — только выражения вызова f.read и условия с len(data). Не меняй имена.", """{"read":"f.read(250001)","test":"len(data)>250000"}""","patch"),
                new("patch-csv","В Python csv.DictReader теряет BOM не во всех файлах. Замени только строку открытия CSV. Чтение текста с BOM и без, переносы обрабатывает csv. Используй path.open, сначала режим r, затем encoding, затем newline. Только JSON с ключом line и вызовом без with.", """{"line":"path.open('r',encoding='utf-8-sig',newline='')"}""","patch"),
                new("plan-1","Составляем план без реальных операций. Пара XA10.CR3 и XA10.xmp. Храни расширения. Если хотя бы одно имя занято, прибавь обоим перед точкой первый свободный суффикс _2, _3 и так далее. При временной ошибке повтори проверку один раз. После успеха отправь пару. Сейчас проверь исходную пару. На каждом шаге только JSON с ключами action (check или submit), raw и xmp.", """{"action":"check","raw":"XA10.CR3","xmp":"XA10.xmp"}""","flow",1),
                new("plan-2","XA10.xmp занято. Следующий шаг?", """{"action":"check","raw":"XA10_2.CR3","xmp":"XA10_2.xmp"}""","flow",2),
                new("plan-3","Временная ошибка проверки. Следующий шаг?", """{"action":"check","raw":"XA10_2.CR3","xmp":"XA10_2.xmp"}""","flow",3),
                new("plan-4","Оба имени свободны. Следующий шаг?", """{"action":"submit","raw":"XA10_2.CR3","xmp":"XA10_2.xmp"}""","flow",4),
                new("vision","Transcribe the five-character alphanumeric code shown in the picture. Then name all three colors in left-to-right order. Required format: CODE, color1, color2, color3.","R7P42, blue, red, green","image"),
                new("context-"+rows,prompt.ToString(),JsonSerializer.Serialize(expected))
            ];
        }
        if(suite!="practical")throw new InvalidDataException("Unknown benchmark suite");
        using var stream=Resource("tasks");
        using var doc=JsonDocument.Parse(stream);
        var tasks=doc.RootElement.EnumerateArray().Select(e=>new Test(e.GetProperty("task").GetString()!,
            e.GetProperty("prompt").GetString()!,e.GetProperty("expected").GetRawText())).ToList();
        tasks.Add(new("ru-edit","Исправь согласование и опечатку, сохрани остальные слова. Верни только предложение. «Я приехал на съёмку и проверяла оба обьектива.»","Я приехал на съёмку и проверил оба объектива.","text"));
        tasks.Add(new("ru-files","Верни только исправленное предложение, замени число в скобках цифрой и согласуй существительное. «Сохранено (три) файл в папке RAW_17.»","Сохранено 3 файла в папке RAW_17.","text"));
        return tasks.ToArray();
    }
    static bool Dirty(string text)=>text.EnumerateRunes().Any(r=>r.Value is >=0x3400 and <=0x9fff or 0xfffd or >=0x20000 and <=0x323af);
    internal static Score Check(Test t,string raw)
    {
        if(t.Kind=="document")return Grade(raw,t.Expected);
        bool dirty=Dirty(raw);
        // The source sentence has no explicit narrator gender. Either consistent correction is valid.
        if(t.Id=="ru-edit" && raw.Trim().Trim('«','»') is
            "Я приехала на съёмку и проверяла оба объектива." or "Я приехала на съёмку и проверила оба объектива." or
            "Я приехал на съёмку и проверял оба объектива.")
            return new(true,0,0,false,false);
        if(t.Kind is "text" or "image")
            return new(raw.Trim().Trim('«','»').Equals(t.Expected,t.Kind=="image"?StringComparison.OrdinalIgnoreCase:StringComparison.Ordinal),0,0,false,dirty);
        try{
            using var doc=JsonDocument.Parse(raw,new(){AllowDuplicateProperties=false,MaxDepth=12});
            var actual=JsonNode.Parse(raw);
            if(t.Kind=="patch" && actual is JsonObject obj)
                foreach(var key in obj.Select(x=>x.Key).ToArray())
                    if(obj[key] is JsonValue v && v.TryGetValue<string>(out string? s))
                        obj[key]=NormalizePatch(s);
            return new(JsonNode.DeepEquals(actual,JsonNode.Parse(t.Expected)),0,0,false,dirty || Dirty(actual?.ToString()??""));
        }catch(JsonException){return new(false,0,0,true,dirty);}
    }
    // Whitespace in Python string literals matters (especially newline='').
    static string NormalizePatch(string source)
    {
        var normalized=new StringBuilder();
        char quote='\0';
        foreach(char ch in source.Trim()){
            if(quote!='\0'){
                if(ch==quote){quote='\0';normalized.Append('\'');}
                else normalized.Append(ch);
            }else if(ch is '"' or '\''){quote=ch;normalized.Append('\'');}
            else if(ch is not (' ' or '\t'))normalized.Append(ch);
        }
        return normalized.ToString();
    }
    internal static bool Repeating(StringBuilder s)
    {
        if(s.Length<256)return false;
        for(int period=1;period<=32;period++){
            int i=s.Length-1;
            for(;i>=s.Length-256+period && s[i]==s[i-period];i--){}
            if(i<s.Length-256+period)return true;
        }
        return false;
    }
}
