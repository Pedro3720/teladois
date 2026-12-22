# Etapa 7b: Androids como monitores extras, pelo cabo. Especificação de design

- **Data:** 21/12/2026
- **Pedido do usuário:** usar dois celulares Android ao mesmo tempo como monitores do PC, escolhendo quais (um, outro ou os dois), com um app instalado no celular. O iPhone não tem mais o app; ele ganha uma página para o Safari numa etapa posterior (7c).
- **Repositórios:** TelaDois (PC e app Android) e Central do Celular (cartão TelaDois).
- **Branches:** `etapa-7b-android-tela` no TelaDois, saindo de `etapa-8-central`; `feat/android-tela` na Central, saindo de `feat/teladois` ou da `main`, se a fase 4 já estiver juntada.

## 1. Decisões aprovadas

| Assunto | Decisão |
| --- | --- |
| App no Android | APK próprio, sem loja, instalado pela Central pelo cabo |
| Toque | Não controla o PC nesta etapa: só tela |
| Quantos | Um interruptor por celular; vários ligados ao mesmo tempo |
| Conexão | Só pelo cabo USB |
| Orientação | Só deitado |
| iPhone | Etapa 7c, página no Safari pelo Wi-Fi |

**Fora desta etapa:** toque, uso sem cabo, celular em pé, som no celular, iPhone.

## 2. O que o usuário vê

### Cartão TelaDois da Central
- O quadro do iPhone continua. O quadro único do Android vira **uma linha por celular no cabo**: nome ("Galaxy A54"), estado e um interruptor "Segunda tela".
- A escolha fica salva por celular. Um celular novo começa desligado.
- Estados e textos de cada linha:

| Estado | Texto | Ação na linha |
| --- | --- | --- |
| `semApp` | App não instalado | Botão **Instalar o app** |
| `appAntigo` | App desatualizado | Botão **Atualizar o app** |
| `instalando` | Instalando… (confirme no celular, se ele pedir) | Nenhuma |
| `desligado` | Pronto | Interruptor |
| `abrindo` | Abrindo… | Interruptor |
| `ligado` | Segunda tela ligada | Interruptor |
| `fechado` | App fechado no celular | Botão **Abrir de novo** |
| `semAutorizacao` | Autorize a depuração USB no celular | Nenhuma |
| `semDriver` | Falta o monitor virtual no PC | Texto de como instalar |
| `erro` | Motivo curto | Interruptor |

- Em Configurações > Celulares, "Painel TelaDois" passa a listar todos os celulares conectados.

### App no celular
- Nome "TelaDois", com o ícone atual.
- **Segunda tela:** tela cheia, deitado, sem barras do sistema, tela sempre acesa. A imagem mantém a proporção e, se sobrar espaço, a borda é preta.
- **Fora dela:** o painel atual (relógio, clima, música), numa WebView em `http://localhost:7101`.
- Se o celular estiver bloqueado, o app acende a tela, mas não passa por cima do bloqueio: o usuário desbloqueia.

## 3. Como funciona

```
Central  --named pipe-->  TelaDois.exe
                            ├─ AndroidScreens: um AndroidScreen por celular ligado
                            │    ├─ adb: am start (abre o app com um código)
                            │    ├─ adb: canal localabstract:teladois (sem porta no PC)
                            │    └─ LinkSession (protocolo atual) + VideoFeedFactory
                            └─ VirtualMonitorPool: um monitor virtual por celular
```

### 3.1 Conexão com cada celular
- O TelaDois abre o canal pelo servidor do adb (`127.0.0.1:5037`): `host:transport:<serial>` e depois `localabstract:teladois`. Cada celular tem o próprio canal. Nenhuma porta nova é aberta no PC e nada fica para trás quando o programa fecha.
- O app escuta nesse socket local. O protocolo é o mesmo do iPhone (`HELLO`, `CONFIG`, `VIDEO`, `VIDEO_END`, `PING`, `PONG`, `SCREEN`, `BYE`), com os mesmos bytes de referência nos testes.
- **Código de abertura:** o TelaDois sorteia 16 bytes a cada abertura e os entrega no `am start`. O app manda esses 16 bytes antes do `HELLO`. Se não baterem, o TelaDois fecha o canal **sem enviar nenhuma imagem**. Assim, outro app do celular que ocupe o mesmo nome não recebe a tela do PC.
- O código nunca vai para o registro. O serial também não: o registro usa o modelo.

### 3.2 Vários monitores virtuais
- O Virtual Display Driver passa de 1 para **3 monitores** no `vdd_settings.xml`: dois Androids e uma reserva para o iPhone.
- `VirtualMonitorPool` empresta um monitor por celular, entregando um `IVirtualMonitor` preso a esse monitor. A fábrica de vídeo atual continua trabalhando com um só, sem saber dos outros.
- O dispositivo do driver é ativado no primeiro empréstimo e desativado só depois que o último termina.
- **Monitor sem celular fica fora do desktop.** Se o Windows ligar algum sozinho ao ativar o driver, o pool o desliga na hora.
- Um celular recebe de volta o mesmo monitor enquanto o TelaDois estiver aberto, para as janelas voltarem ao lugar certo.
- O iPhone atual passa a usar o mesmo pool.
- A regra existente continua: o TelaDois nunca muda um monitor que não seja do driver.

### 3.3 Tamanho de cada monitor
Os dois celulares têm quase o mesmo tamanho físico, então o objetivo é o texto ficar parecido nos dois, em escala 100%.

| Celular | Tela | Monitor inicial | Outros tamanhos já no driver |
| --- | --- | --- | --- |
| A54 | 2340×1080 | 1338×618 | 1560×720, 1872×864, 2340×1080 |
| A12 | 1600×720 | 1334×600 | 1600×720 |

- Regra geral: largura a partir de 2000 usa ÷ 1,75; abaixo disso, ÷ 1,2; sempre no par mais próximo.
- Os outros tamanhos entram no driver desde já porque mudar o arquivo depois pede administrador. O valor final é decidido com o usuário no teste.

### 3.4 Vídeo
- Mesmo caminho do iPhone: `ddagrab`, H.264 na placa, sem B-frames, 60 quadros por segundo. Um processo do FFmpeg por celular.
- No Android **não há "duplicar" como reserva**: sem o driver, a linha mostra `semDriver`. Duplicar outro monitor sem avisar confundiria quem pediu uma tela extra.
- No app, `MediaCodec` desenha direto num `SurfaceView`, com o modo de baixa latência quando o aparelho oferecer. Imagens atrasadas são descartadas sem quebrar a sequência do H.264: o app descarta na exibição, nunca antes de decodificar.

### 3.5 Instalação do app
- O APK acompanha o TelaDois em `android/TelaDois.apk`. A Central pede, o TelaDois instala com `adb install -r` só no celular escolhido.
- A versão instalada é lida com `dumpsys package` e comparada com a do APK que acompanha o TelaDois.
- **Montagem:** Kotlin sem bibliotecas externas, `minSdk 29`, em `android/`. O GitHub Actions testa e gera o APK sem assinatura.
- **Assinatura:** feita neste PC com uma chave própria, guardada fora do git. Se a chave se perder, basta desinstalar e instalar de novo: o app não guarda dados importantes.
- Permissão pedida: só `INTERNET`, por causa do painel e do clima.

## 4. Canal de comandos da Central

Os campos e comandos atuais continuam. Entram:

- `estado` ganha `celulares`:
```json
{"celulares":[{"id":"<serial>","modelo":"SM A546E","segundaTela":true,"estado":"ligado","mensagem":null}]}
```
- `{"cmd":"segundaTela","id":"...","ligado":true}`: salva a escolha e liga ou desliga. "Abrir de novo" usa este mesmo comando.
- `{"cmd":"instalarApp","id":"..."}`: responde na hora; o andamento aparece em `estado`.
- Celular que não está no cabo devolve `{"erro":"celular não encontrado"}`.

O `id` só circula entre os dois programas neste PC. A Central valida o formato antes de repassar.

## 5. Quando algo dá errado

| Situação | O que acontece |
| --- | --- |
| Cabo solto | O monitor daquele celular some e as janelas voltam aos outros. Ao reconectar, o app abre e o monitor volta sozinho |
| App fechado no celular | O monitor some, a linha vira `fechado` e o app **não** reabre sozinho |
| Um celular falha | O outro continua sem interrupção |
| FFmpeg cai | A captura reinicia como hoje; após falhas seguidas, a linha vira `erro` |
| Celular bloqueado ao ligar | A linha fica em `abrindo`; após 20 s sem conexão vira `erro`, com "Desbloqueie o celular e tente de novo" |
| Código não confere | Canal fechado, nenhuma imagem enviada, linha em `erro` |
| TelaDois fecha | Todos os monitores virtuais saem do desktop e o driver é desativado |
| TelaDois morre de repente | Na próxima abertura, todos os monitores do driver que sobraram são retirados, não só o primeiro |

## 6. Provas antes de construir

Nada do restante começa antes destas três respostas:

1. **Dois monitores e dois vídeos na placa AMD deste PC:** instalar o driver com 3 monitores, ligar dois e capturar os dois juntos durante 5 minutos com movimento. Passa com pelo menos 55 quadros por segundo em cada um e atraso p95 de até 60 ms na bancada. Se não passar, testar nesta ordem: 30 quadros por segundo no segundo celular, depois nos dois, depois tamanho menor.
2. **Monitores ociosos:** conferir se o Windows liga sozinho os que não têm celular e se dá para mantê-los fora do desktop.
3. **App mínimo nos dois celulares:** instalar pelo adb no Android 17 e no 12, abrir com `am start` e trocar bytes pelo `localabstract`.

O driver é o Virtual Display Driver 25.7.23, baixado do GitHub oficial com SHA-256 e assinatura conferidos pelo script que já existe. O download, a instalação como administrador e a confirmação nos celulares dependem do usuário.

## 7. Testes

- **PC (xUnit):** pool (dois empréstimos, devolução fora de ordem, dispositivo desativado só no fim, ociosos fora do desktop, nunca tocar em monitor físico); canal do adb com servidor falso; código errado não recebe imagem; dois celulares, com a queda de um sem afetar o outro; comandos novos; tamanhos da seção 3.3; sobras retiradas na abertura.
- **App (JUnit no GitHub Actions):** protocolo com os mesmos bytes de referência, código de abertura e divisão das mensagens.
- **Central (pytest):** linhas do cartão, validação do `id`, cada estado, dois celulares e prévia visual.
- **Real, com o usuário:** ligar um, outro e os dois; arrastar janelas; soltar e reconectar um cabo; fechar o app; usar a webcam com a segunda tela ligada; sair da Central.
- **Atraso:** foto do cronômetro no PC e no celular. Meta de até 80 ms no A54 e até 120 ms no A12.

## 8. Pronto quando

1. O A54 e o A12 funcionam juntos como dois monitores do Windows, cada um com seu interruptor.
2. Desligar um não afeta o outro, e nenhum monitor virtual sobra depois de desligar os dois.
3. O app é instalado pela Central, sem linha de comando.
4. As metas de atraso foram medidas e registradas em `docs/medicoes/`, mesmo que não tenham sido atingidas.
5. As suítes dos dois repositórios e a CI estão verdes, e a revisão da equipe Coral foi feita.
