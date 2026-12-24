namespace AudionSystemManager.Kits;

public static partial class BasaltServerKit
{
    public static string ClientMarkdown(Plan plan)
    {
        var model = Model(plan);
        if (plan.Address.Length != 0) _ = PrivateAddress(plan.Address);
        var api = plan.Api.AbsoluteUri;
        var openCode = LocalAiKit.OpenCodeConfig(plan.Api, ModelId, true, ModelId, KeyVariable, model.Context);
        var access = plan.Address.Length == 0 ? "На сервере. Для ноутбука экспортируй файл после включения LAN/VPN." :
            "Через доверенную LAN или VPN. IPv4 клиента должен быть в списке на сервере.";
        return $$"""
            # Подключить клиент к Basalt

            - Сервер — {{Environment.MachineName}}.
            - OpenAI Base URL — `{{api}}`.
            - Модель API — `{{ModelId}}`.
            - Контекст текущей модели — {{model.Context}} токенов.
            - Доступ — {{access}}

            ## Задача агенту на клиенте

            1. Проверь доступность `{{api}}/models`. Ответ 401 до авторизации подтверждает, что API отвечает. При тайм-ауте проверь сеть, VPN и разрешённый на сервере IPv4 клиента.
            2. Установи OpenCode на клиенте, если его ещё нет. В Dev Manager выбери **Сценарии → Установка → OpenCode** или выполни `--run opencode install --mode portable`. Для другой ОС используй [установку OpenCode](https://opencode.ai/docs/).
            3. Добавь провайдер `{{ModelId}}` из JSON в конфиг нужного проекта. Сохрани существующие настройки. Поле `model` добавляй, когда владелец выбирает этот профиль по умолчанию.
            4. Владелец передаёт ключ через переменную окружения `{{KeyVariable}}` в процесс, который запускает OpenCode. Значение берётся из хранилища владельца. В конфиге остаётся ссылка на переменную.
            5. Проверь `GET /v1/models` с авторизацией и короткую генерацию через `POST /v1/chat/completions`. Сообщи адрес, ID модели и результат проверки без значения ключа.

            ~~~json
            {{openCode}}
            ~~~

            ## Клиенты

            - **bb** — выбери агент OpenCode через ACP и модель `{{ModelId}}/local-model` на машине, где работает агент. [Настройка bb](https://github.com/get-bb/bb/blob/main/docs/configuration.md).
            - **VS Code** — OpenCode в терминале или расширение с поддержкой OpenAI-совместимого Base URL. Для другого IDE используй его настройки провайдера.
            - **Zed** — добавь OpenAI-compatible provider в Agent Settings. **T3 Code** — выбери OpenCode в Settings → Providers.
            - **Passenger, Herdr, Orca** — работай с тем же OpenCode в каталоге проекта. Passenger может дать ему свои инструменты сборки и отладки через MCP.
            - **Anthropic-совместимый клиент** — Base URL `{{api[..^3]}}`, путь `/v1/messages`, ключ в `x-api-key`.

            Модель и веса остаются на сервере. Панель Basalt доступна на сервере по адресу `http://127.0.0.1:{{plan.Port}}/`.
            """ + "\n";
    }
}
