using static AudionSystemManager.Kits.WorkspacePlan;

namespace AudionSystemManager.Kits;

// A task is a starting point. Keep the chosen device, folder, port and client.
internal sealed record LocalTask(string Id,string Ru,string En,string Blackwell,string Other,
    int Context,int Limit,string Effort,bool Vision=false)
{
    internal static readonly LocalTask[] All = [
        new("assistant","Универсальный помощник","General assistant",Glimmer.Compact,Glimmer.Small,32768,8192,"medium",true),
        new("coding","Программирование","Programming",Glimmer.Compact,Glimmer.Small,65536,16384,"high"),
        new("complex","Сложные задачи","Complex tasks",Glimmer.Compact,Glimmer.Small,65536,32768,"xhigh"),
        new("document-vision","Документы и Vision","Documents and Vision",Glimmer.Compact,Glimmer.Small,131072,16384,"high",true),
        new("sort","Сортировка файлов","File sorting",Glimmer.Compact,Glimmer.Small,16384,4096,"low"),
        new("analysis","Глубокий анализ","Deep analysis","glimmer-gsq-rco-iq3_xxs","glimmer-gsq-rco-iq3_xxs",16384,8192,"high"),
        new("documents","Большие документы","Long documents",Glimmer.Compact,Glimmer.Small,65536,16384,"medium"),
        new("agent","Агентская работа","Agent work","inkling-basalt","inkling-local",32768,8192,"medium"),
        new("batch","Массовая обработка","Batch processing","qwen4-basalt",LocalServer.QwenId,16384,4096,"low"),
        new("ocr","Распознавание документов","Document OCR","gemma-basalt","gemma-local",16384,8192,"auto",true)
    ];

    internal string ModelFor(Device gpu)=>gpu.BasaltCompatible ? Blackwell : Other;
    internal ChatGeneration Chat => new(Limit,Effort);
    internal string? Check(Device? gpu,int ram,bool en)
    {
        if (gpu==null || !LocalAgent.IsRtx(gpu))
            return en ? "Select an RTX GPU first." : "Сначала выбери RTX.";
        if (Glimmer.Is(ModelFor(gpu)) && (gpu.Total<11500 || gpu.Free<4096 || ram<16))
            return en ? "Glimmer presets require 12 GB VRAM, 4 GB free and 16 GB RAM." :
                "Для профилей Glimmer нужны 12 ГБ VRAM, из них 4 ГБ свободны, и 16 ГБ RAM.";
        // Conservative floor based on the 12 GiB test card, no extra draft.
        if (Glimmer.Is(ModelFor(gpu)) && Context>=65536 && gpu.Free<(Context>=131072?10500:9800))
            return en ? "Free more GPU memory for the long context or start with General assistant at 32K." :
                "Для длинного окна освободи видеопамять или начни с «Универсального помощника» на 32K.";
        if (ModelFor(gpu)==LocalServer.QwenId && ram<60)
            return en ? "The Qwen4 preset on Strata targets 64 GB RAM." : "Профиль Qwen4 для Strata рассчитан на 64 ГБ RAM.";
        return null;
    }
}
