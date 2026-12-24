using AudionSystemManager.Core;

namespace AudionSystemManager.Kits;

// Labels describe memory trade-offs. Keep technical IDs and on-disk filenames stable.
internal static class GlimmerGuide
{
    internal sealed record Guide(string Label,string Detail,string Size);
    internal static Guide Describe(string id,bool english)
    {
        var p=Glimmer.Get(id);
        var (label,detail)=id switch
        {
            Glimmer.Small => english
                ? ("Save memory","Smallest Strata build. More room for context and Vision. Try this first on 12 GB.")
                : ("Экономия памяти","Самая лёгкая сборка Strata. Больше места для контекста и Vision. Начни с неё на 12 ГБ."),
            "glimmer-gsq-rco-iq2_s" => english
                ? ("Balanced","Less compression than IQ2_XS. Try this for short tasks with DFlash 2 off.")
                : ("Баланс","Сжатие слабее, чем у IQ2_XS. Попробуй на коротких задачах без DFlash 2."),
            "glimmer-gsq-rco-iq3_xxs" => english
                ? ("Quality first","Good candidate for precise text extraction. On 12 GB check free VRAM before increasing the context.")
                : ("Приоритет качества","Для извлечения точных данных из текста. На 12 ГБ проверь запас VRAM перед увеличением окна."),
            "glimmer-gsq-rco-iq3_s" => english
                ? ("Least compressed","Largest Strata build here. Very little headroom on 12 GB. Compare accuracy with IQ3_XXS.")
                : ("Минимум сжатия","Самая крупная сборка Strata в списке. На 12 ГБ почти нет запаса. Сравни точность с IQ3_XXS."),
            Glimmer.Compact => english
                ? ("Save memory","First choice for 12 GB Blackwell with Vision. Leave DFlash 2 off.")
                : ("Экономия памяти","Стартовый вариант для Blackwell 12 ГБ с Vision. Оставь DFlash 2 выключенным."),
            "glimmer-basalt-250" => english
                ? ("Balanced","Less compression than STQ 2.00. Failed to fit our 12 GB test card. Try on 16 GB.")
                : ("Баланс","Меньше сжатия, чем у STQ 2.00. На тестовой карте 12 ГБ не поместилась. Попробуй на 16 ГБ."),
            "glimmer-basalt-300" => english
                ? ("Quality first","Needs more memory than STQ 2.50. Start without DFlash 2 and check headroom.")
                : ("Приоритет качества","Требует больше памяти, чем STQ 2.50. Сначала проверь запас без DFlash 2."),
            "glimmer-basalt-350" => english
                ? ("Less compression","For larger GPUs. Extra weight memory leaves less space for long inputs.")
                : ("Меньше сжатия","Для карт с большим запасом VRAM. Чем больше места занимают веса, тем меньше остаётся на длинный вход."),
            "glimmer-basalt-nvfp4" => english
                ? ("Large GPU","Four-bit floating point on Blackwell. Largest Basalt package here. Try on 24 GB or more.")
                : ("Для больших карт","Четырёхбитный формат Blackwell. Самый крупный пакет Basalt в списке. Ориентир — от 24 ГБ."),
            "q8" => english ? ("Vision · compact","Q8_0 projector for reading images. Try this first.")
                : ("Vision · компактный","Проектор Q8_0 для чтения изображений. Начни с него."),
            "bf16" => english ? ("Vision · full size","16-bit image projector. Uses more memory than Q8_0.")
                : ("Vision · полный","16-битный проектор изображений. Занимает больше памяти, чем Q8_0."),
            "draft" => english ? ("DFlash 2 · optional","Draft model for faster generation. Needs extra VRAM.")
                : ("DFlash 2 · по желанию","Черновая модель для ускорения генерации. Требует дополнительную VRAM."),
            _ => throw new ArgumentOutOfRangeException(nameof(id))
        };
        return new(label,detail,(p.Artifact.Asset.Bytes/1e9).ToString("0.00",english ?
            System.Globalization.CultureInfo.InvariantCulture : System.Globalization.CultureInfo.GetCultureInfo("ru-RU"))+(english ? " GB" : " ГБ"));
    }

    internal static Guide For(string id)=>Describe(id,Lang.Code=="en");
    // Never rank next-token agreement alongside task score recovery.
    internal static string Metric(string id,bool en)
    {
        var metric=id switch {
            Glimmer.Small => ("2.50","95.9"), "glimmer-gsq-rco-iq2_s"=>("2.75","98.1"),
            "glimmer-gsq-rco-iq3_xxs"=>("3.00","99.7"),"glimmer-gsq-rco-iq3_s"=>("3.24","98.8"),
            Glimmer.Compact=>("2.09","84.90"),"glimmer-basalt-250"=>("2.59","89.61"),
            "glimmer-basalt-300"=>("3.09","92.43"),"glimmer-basalt-350"=>("3.59","94.27"),
            "glimmer-basalt-nvfp4"=>("≈4.5","93.10"),_=>("","")};
        if(metric.Item1=="")return "";
        var text=metric.Item1+" bpw · "+(Glimmer.IsStrata(id) ? (en?"Score":"Балл") : "Top-1")+" "+metric.Item2+"%";
        return en ? text : text.Replace('.',',');
    }
    internal static string Tip(string id)
    {
        var g=For(id);
        bool en=Lang.Code=="en";
        var note=Glimmer.IsStrata(id) ?
            (en?"ISTA-DASLab · mean score relative to BF16 on AIME25, GPQA Diamond and LiveCodeBench v6.":
                "ISTA-DASLab · доля среднего балла BF16 на AIME25, GPQA Diamond и LiveCodeBench v6.") :
            (en?"Basalt · next-token agreement with BF16 on 417 conversations. Not task accuracy.":
                "Basalt · совпадение следующего токена с BF16 в 417 диалогах. Не измеряет долю решённых задач.");
        if(id==Glimmer.Compact) note+=en ? "\nReasoning 95.06% · tools 94.89% · code 91.43%" :
            "\nРассуждения 95,06% · инструменты 94,89% · код 91,43%";
        return (Glimmer.Is(id) ? Glimmer.Get(id).Title+" · " : "")+g.Size+"\n"+g.Detail+(Glimmer.Is(id) ? "\n"+Metric(id,en)+"\n"+note : "");
    }
    internal static string? FromFile(string file)=>Glimmer.Weights.FirstOrDefault(p=>
        Path.GetFileName(p.Artifact.Asset.File)==Path.GetFileName(file))?.Id ??
        new[]{"q8","bf16","draft"}.FirstOrDefault(id=>Glimmer.Part(id)==file);
}
