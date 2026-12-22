# Provas da segunda tela nos Androids (Etapa 7b, parte 1), 21/12/2026

Plano: `docs/superpowers/plans/2026-12-21-etapa-7b1-provas-android.md`. Arquivos brutos, fora do git: `builds/bancada/`.

## Ambiente

| Item | Valor |
| --- | --- |
| PC | Ryzen 5 5600G, AMD Radeon Graphics (driver 31.0.12042.4), Windows 11, monitor físico 1600x900 a 60 Hz |
| Monitor virtual | Virtual Display Driver 25.7.23, com 3 monitores |
| FFmpeg | build N-128251 de 31/10/2026 |
| Celulares | Galaxy A54 (Android 17) e Galaxy A12 (Android 12), pelo cabo |

## Resumo

| Prova | Resultado |
| --- | --- |
| 1. Dois monitores e dois vídeos | **Não passou** no pior caso (os dois em movimento). Passa quando só um está em movimento |
| 2. Monitores sem celular | Passou: dá para mantê-los fora do desktop |
| 3. App e cabo | Passou nos dois celulares |

## Prova 1: dois monitores e dois vídeos

Meta: pelo menos 55 quadros por segundo em cada monitor e atraso p95 de até 60 ms. "Atraso" vai da troca na tela até a imagem comprimida, sem cabo nem celular.

| Caso | Compressão | Duração | Imagens por segundo | Mediana | p95 |
| --- | --- | --- | --- | --- | --- |
| 1 monitor | `amf-download` | 15 s | 60,0 | 24,5 ms | 38,9 ms |
| 1 monitor | `amf-vpp` | 12 s | 60,0 | 19,4 ms | 34,3 ms |
| 2 monitores, só um em movimento | `amf-vpp` | 12 s | 60,0 | 21,2 ms | 34,6 ms |
| 2 em movimento | `amf-download` | 30 s | ver abaixo | 76,4 ms | 129,0 ms |
| 2 em movimento | `amf-vpp` | **300 s** | ver abaixo | 66,2 ms | 119,8 ms |
| 2 em movimento, um limitado a 30 | `amf-vpp` | 12 s | ver abaixo | 57,6 ms | 100,3 ms |
| 2 em movimento, os dois a 30 | `amf-vpp` | 12 s | ver abaixo | 67,8 ms | 118,3 ms |

Na saída comprimida a taxa é sempre 60, porque o FFmpeg repete imagens. O que importa são as imagens **novas**, contadas com `ddagrab` sem repetição, por fora da bancada (6 s por caso):

| Movimento | Tamanhos | Monitor 1 | Monitor 2 |
| --- | --- | --- | --- |
| Só no 1 | 1338x618 e 1334x600 | 60,2/s | 2,0/s |
| Só no 2 | 1338x618 e 1334x600 | 0,7/s | 60,2/s |
| Nos dois | 1338x618 e 1334x600 | 45,0/s | 43,5/s |
| Nos dois, só captura, sem comprimir | 1338x618 e 1334x600 | 46,8/s | 47,7/s |
| Nos dois, captura a 60 e a 30 | 1338x618 e 1334x600 | 43,9/s | 30,0/s |
| Nos dois, captura a 30 | 1338x618 e 1334x600 | 30,2/s | 30,2/s |
| Nos dois | 1560x720 e 1600x720 | 38,2/s | 42,6/s |
| Nos dois | 2340x1080 e 1600x720 | 31,5/s | 35,9/s |

Nos 5 minutos seguidos, o monitor 2 recebeu de 35 a 40 imagens novas por segundo em cada minuto (menor janela de 5 s: 25). Oscila, sem piora contínua.

**O que limita:** não é a compressão. Só capturando, a taxa já cai para cerca de 47, com a parte 3D da placa perto de 30% e a de vídeo entre 10% e 17%. A perda aparece quando o Windows compõe dois monitores virtuais em movimento ao mesmo tempo. A causa exata (Windows, driver virtual ou driver da AMD) não foi isolada.

**Ressalva sobre o atraso com os dois em movimento:** nesse caso o relógio da bancada (`DwmFlush`) também cai para perto de 25 voltas por segundo, então esses atrasos podem estar inflados. O número confiável será o da foto do cronômetro nos celulares.

**Achado para o app:** nesta placa o `amf-d3d11` falha em qualquer tamanho (SubmitInput, erro 18) e o app caía no `amf-download`, que copia cada imagem para a memória. O perfil novo `amf-vpp` faz tudo na placa: com dois monitores, o uso do processador caiu de 26% para 8%. Ele entrou na lista de perfis do app.

## Prova 2: monitores sem celular

- Ao ativar o driver, os 3 monitores aparecem em 1 a 4 s, e o Windows ligou **2 deles sozinho**.
- Tirados do desktop na hora, nenhum voltou durante os 5 minutos.
- No fim de todas as rodadas sobraram 0 ligados, e o dispositivo ficou desativado.

## Prova 3: app e cabo

| Celular | Instalação | Código | Ida e volta, mediana e p95 | Velocidade |
| --- | --- | --- | --- | --- |
| Galaxy A54 | Sem erro | Confere | 0,81 e 2,03 ms | 247 Mbps |
| Galaxy A12 | Sem erro | Confere | 0,39 e 0,77 ms | 212 Mbps |

O vídeo usa cerca de 12 Mbps por celular. O A12 estava na tela de bloqueio e mesmo assim o app abriu a conexão; então a conexão sozinha não prova que a imagem está visível. Nos dois, quem conecta pelo cabo aparece com uid 2000 (o serviço do adb), então a versão final pode recusar qualquer outro.

## Decisão

Do Pedro, em 21/12/2026: **um celular por vez** como segunda tela, a 60 quadros por segundo. O driver volta a ter 1 monitor. Falta medir cada tamanho com um celular só por 5 minutos; até aqui, um monitor em 1338x618 manteve 60 por segundo em rodadas de 12 a 15 s.
