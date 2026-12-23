# Etapa 7d: modo descanso novo, Meu dia e vídeo do podcast (design)

- **Data:** 22/12/2026. **Estado:** visual aprovado pelo Pedro; texto conferido e aprovado em 22/12/2026.
- **Repositórios:** TelaDois (painel web, PC e app Android) e Zênite (chave e rota de leitura).
- **Ordem:** 7d-1 visual e pulo de 15 s; 7d-2 Meu dia com o Zênite; 7d-3 vídeo do podcast. Cada parte tem plano, testes e uso próprios.

## 1. O problema

O relógio aparece cortado nos celulares. Causa provável, achada no código e ainda não comprovada no aparelho: o Android está com a letra em 150% e a WebView aplica esse aumento ao painel. Além disso, o visual não agradou, faltam compromissos e tarefas, e os controles não servem bem para podcast.

## 2. O que o usuário vê

Três páginas, deslizando na horizontal: **Meu dia, Relógio, Música**. O painel abre no Relógio, então cada uma das outras fica a um gesto.

### Relógio
- Fundo preto. Hora grande e branca à esquerda, data por extenso em cima, com a temperatura quando houver.
- Bateria no canto superior direito: anel fino, raio só quando está carregando e a porcentagem ao lado.
- Embaixo, o próximo compromisso de hoje ("Próximo: 18:00 Dentista"). Sem compromisso ou sem Zênite, a linha some.
- O mini player sai desta página: a música fica na página dela.

### Música
- Capa quadrada na altura toda da tela, encostada na borda esquerda. O resto é preto.
- Título em até duas linhas, artista e cinco botões: faixa anterior, voltar 15 s, tocar ou pausar, avançar 15 s, próxima faixa.
- Barra com o tempo passado e o que falta.
- Se o tocador não aceitar mudar a posição, os dois botões de 15 s somem.

### Meu dia
- À esquerda, o próximo compromisso: quanto falta, título, hora e, embaixo, o seguinte.
- À direita, até quatro tarefas pendentes e "mais N" quando houver outras. Só leitura.
- Ordem das tarefas: atrasadas, de hoje, prioridade alta, demais (na ordem do Zênite).
- Mensagens: "Nada marcado para hoje", "Nenhuma tarefa pendente", "Sem conexão com o Zênite" (mantendo os últimos dados e a hora deles) e "Conecte o Zênite no PC".

### Vídeo do podcast (7d-3)
- Quando o PC toca um podcast e o mesmo episódio está no YouTube, o vídeo entra no lugar da capa, sem corte e **sem som**. O áudio continua no PC.
- À direita do vídeo ficam voltar 15 s, pausar e avançar 15 s. Um toque no vídeo mostra título, tempo, troca de faixa e o ajuste de sincronia.
- Sem episódio correspondente, sem internet ou com erro, continua a capa.
- A opção "Vídeo do podcast" liga e desliga. Desligada, nada é procurado nem baixado.

## 3. Como funciona

### 7d-1: visual e pulo
- **Letra:** `settings.textZoom = 100` na WebView do painel. O app passa para a versão 5.
- **Tipografia:** fonte do sistema do Android, peso 600, sem baixar nada. Tamanhos limitados pela largura **e** pela altura, para nunca cortar.
- **Pulo:** o PC soma ou tira 15 s da posição atual e usa `TryChangePlaybackPositionAsync`, sem passar do começo nem do fim. O protocolo ganha as ações `back15` e `forward15` e, no estado da mídia, `canSeek`.
- A tela preta por tempo sem toque continua como hoje.

### 7d-2: Zênite
- No Perfil do Zênite, "Painel do celular" gera um **código** mostrado uma vez só. Dá para cancelar ou trocar quando quiser.
- O banco guarda só o SHA-256 da chave (256 bits aleatórios), com data de criação e último uso. Uma chave por conta.
- `GET /api/painel`, com `Authorization: Bearer`, devolve apenas os compromissos de hoje (título, início, fim, dia inteiro) e as tarefas pendentes (título, prioridade, prazo). Chave errada ou cancelada: 401. Nenhuma outra parte do Zênite aceita essa chave.
- As repetições usam a mesma regra do calendário do Zênite, no fuso de São Paulo.
- O código leva o endereço (só `https`) e a chave. O Pedro cola na janela "Painel do celular" do TelaDois, aberta pela bandeja ou pelo cartão da Central. O PC guarda cifrado com DPAPI, na conta do Windows.
- O PC consulta a cada 5 minutos e ao conectar um celular, e repassa pelo WebSocket. O celular nunca recebe a chave. Títulos e chave nunca vão para o registro.

### 7d-3: vídeo
- **Achar o episódio:** com 15 minutos ou mais de duração, o PC busca o título na YouTube Data API e compara título e duração. Aceita quando as palavras do título batem e a diferença é de até 60 s. Com exatamente as mesmas palavras e números, sem contar o nome do canal, e se for o único vídeo assim, aceita até 20 min de diferença. Havendo dúvida, não mostra vídeo. A resposta fica guardada por episódio.
- A chave da API é do Pedro, limitada à YouTube Data API, e fica cifrada como a do Zênite. A busca envia ao Google o título do episódio.
- **Tocar:** player oficial do YouTube dentro do painel, mudo, no celular. O PC não baixa nem decodifica esse vídeo.
- **Sincronizar:** o PC manda posição, estado e velocidade. O celular compara com o vídeo quatro vezes por segundo. Diferença de 0,25 s a 3 s é corrigida mudando a velocidade do vídeo mudo até encostar, porque a demora do salto do YouTube varia (até 1,6 s no A54); acima de 3 s, salta. Quando o tocador não informa a velocidade (caso do Spotify), o PC a deduz pelo avanço da posição. Pausa e pulo valem na hora.
- **Durações diferentes:** a contagem parte do **começo** dos dois. Diferença no fim não atrapalha. Quando passa de 60 s, o app supõe que a sobra do YouTube está na abertura (medido num episódio real: 12min41s de 13min05s), liga a legenda e abre o ajuste (10 s e 0,5 s) para a pessoa acertar uma vez; o ajuste fica salvo só para aquele vídeo.
- O ajuste fica salvo por episódio e vira sugestão para o próximo do mesmo canal do YouTube, porque o Windows não informa o nome do podcast.
- Se o Spotify passar do fim do vídeo, volta a capa.
- Anúncio inserido no meio de só um dos lados muda a diferença dali em diante. O ajuste manual corrige; detectar isso sozinho fica fora desta etapa.
- Enquanto o vídeo toca, a tela não apaga por tempo.

## 4. O que já foi medido (22/12/2026)

- No app do Spotify para Windows, avançar e voltar 15 s pelo controle de mídia funcionou.
- O player do YouTube tocou mudo a partir de um ponto escolhido; pular 15 s levou cerca de 0,1 s no PC.
- Um episódio de 1:26:00 no Spotify e 1:26:06 no YouTube, comparando o som dos dois:

| Ponto | Diferença | Semelhança do som |
| --- | --- | --- |
| 1 min | 0,00 s | 0,99 |
| 25 min | -0,01 s | 1,00 |
| 50 min | +0,01 s | 0,98 |
| 1 h 24 min | +0,01 s | 1,00 |

Os 5 s a mais ficam só no fim. É **um** episódio: faltam outros, inclusive um em que o vídeo é mais curto, e a medição no celular.

## 5. Alternativa descartada: copiar o vídeo do Spotify

A captura da janela saiu preta em duas tentativas com o episódio tocando e mostrou a imagem numa terceira, com ele pausado. O motivo não foi esclarecido. Mesmo funcionando, exigiria a janela aberta e visível e faria o PC capturar e codificar vídeo o tempo todo, que é o peso que o Pedro quer evitar.

## 6. Falhas

| Situação | O que acontece |
| --- | --- |
| PC desligado ou fora do cabo | Só o relógio, como hoje |
| Zênite fora do ar | Últimos dados com a hora; nova tentativa em 5 min |
| Chave cancelada (401) | Apaga os dados do celular e pede para conectar de novo |
| Meia-noite | Os dados do dia anterior somem e o PC consulta de novo |
| Cota da busca do YouTube acabou | Capa até o dia seguinte |
| Vídeo não permite tocar fora do YouTube | Capa |

## 7. Testes

- **Web (Playwright e unitários):** as três páginas em 832x384 e na tela do A12, letra do sistema em 150%, nada cortado, títulos longos, `canSeek` falso, dia vazio, dados velhos, virada do dia, regra de correção da sincronia.
- **PC (xUnit):** pulo nos limites, protocolo, cliente do Zênite (200, 401, fora do ar, `http` recusado), nada sensível no registro, escolha do vídeo.
- **Zênite:** chave certa, errada e cancelada, separação entre contas, repetições e fuso.
- **Nos celulares:** relógio sem corte no A54 e no A12, com a letra em 150%.
- **Sincronia (aceite da 7d-3):** três podcasts com durações diferentes, um deles com o vídeo mais curto; cinco pontos em cada; diferença de até 0,5 s; dez pulos seguidos, pausa longa e velocidade 1,5x. Medir também processador e memória do PC com o vídeo ligado e desligado.

### Resultado do aceite da 7d-3 (22/12/2026)

| Medida | Resultado |
| --- | --- |
| Diferença entre áudio e vídeo ao longo do episódio | três podcasts, 3 ou 4 pontos em cada, variação de até 0,5 s |
| Tocando, nos dois celulares | até 0,1 s do ponto |
| Dez pulos seguidos em 1x | até 0,2 s para frente; para trás, até 0,9 s logo após e menos de 0,1 s em cerca de 30 s |
| Velocidade 1,5x | até 0,1 s, também depois de pulos; leva cerca de 20 s para acertar ao abrir |
| Pausa de cerca de 7 min | 0,3 s na volta e menos de 0,1 s em 10 s, nos dois |
| PC com o vídeo ligado | 0,02% de processador e 98 MB no TelaDois |
| Temperatura em 30 min, no cabo, parte sem vídeo | A12 até 29,1 °C, A54 até 27,9 °C |
| Internet em 1,5x, amostra de 1 min por celular | 22 a 25 MB por minuto, perto de 1,4 GB por hora em cada um |

Não testado em aparelho real: vídeo mais curto que o episódio, anúncio no meio e o quinto ponto de cada episódio.

## 8. Fora do escopo

Marcar tarefa como feita, criar compromisso, vídeo com som no celular, detecção automática de anúncio e iPhone.
