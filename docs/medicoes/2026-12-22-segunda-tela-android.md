# Segunda tela nos Androids (Etapa 7b, parte 2), 22/12/2026

Plano: `docs/superpowers/plans/2026-12-21-etapa-7b2-segunda-tela-android.md`. App na versão 3 (0.3.0). Registros brutos, fora do git: `builds/`.

## Fluidez

Meta: média de pelo menos 55 imagens por segundo na tela, um celular por vez. "Na tela" conta as imagens que o Android informou ter mostrado.

| Celular | Situação | Duração | Enviadas | Na tela | Pior 5% | Mínimo | Puladas |
| --- | --- | --- | --- | --- | --- | --- | --- |
| Galaxy A12 (1334x600) | Vídeo a 60 | 293 s | 60,6 | 60,6 | 60 | 54 | 0 |
| Galaxy A12 | Sem vídeo de teste | 17 s | - | 60,2 | - | 58 | - |
| Galaxy A54 (1338x618) | Vídeo a 60 | 302 s | 60,6 | 60,3 | 57 | 52 | 76 |
| Galaxy A54 | Vídeo a 60, interrompido | 104 s | 60,5 | 60,5 | 60 | 58 | 1 |
| Galaxy A54 | Vídeo a 30 | 19 s | 60,5 | 60,6 | 56 | 56 | 3 |
| Galaxy A54 | Sem vídeo de teste | 22 s | 60,3 | 59,4 | 56 | 55 | 29 |
| Galaxy A54 | Sem vídeo de teste | 903 s | 60,5 | 59,4 | 55 | 50 | 1027 |

- Os dois passam da meta. Tempo médio no celular, de receber a decodificar: 14 a 16 ms.
- O primeiro teste de 5 minutos no A54 foi interrompido: outro programa abriu o Chrome no celular por adb aos 104 segundos, e a segunda tela fechou, como previsto quando o app sai da frente. A repetição foi até o fim.
- Sem o vídeo de teste, o envio do PC fica irregular (53 a 65 por segundo, contra 59 a 63 com ele). No A54 as imagens às vezes chegam juntas e cerca de 2% são puladas; no A12 isso não aconteceu.
- A 30 quadros o PC continua enviando 60 por segundo, repetindo imagens.

## Testes de uso

| Teste | Resultado |
| --- | --- |
| 1. Atualizar o app pelo menu | Passou nos dois |
| 2. Ligar o A54 e usar o monitor | Passou |
| 3. Trocar do A54 para o A12 | Passou |
| 4. Tirar e recolocar o cabo | Passou duas vezes: o monitor some em menos de 1 s e a imagem volta sozinha em menos de 2 s depois de o celular reconectar |
| 5. Fechar o app no celular e reabrir | Passou 3 de 3 vezes, em 2,5 s, com a tela do PC acesa. Feito pelo canal de comandos; falta conferir pelo menu |
| 6. Ligar com o celular bloqueado | Parcial: pede para desbloquear e desiste em 20 s. Falta desbloquear durante a espera |
| 7. Webcam pela Central no outro celular | Pendente |
| 8. Sair sem sobrar monitor virtual | Passou: nenhum processo e só o monitor físico no Windows |

Os seriais dos dois celulares não aparecem no registro desde a abertura desta versão.

## Limite encontrado: tela do PC apagada

Neste PC o Windows apaga a tela depois de 5 minutos sem uso. Com ela apagada o Windows não desenha, e uma captura nova não recebe nenhuma imagem: ligar a segunda tela nesse momento falha com "A imagem parou. Desligue e ligue de novo". Uma segunda tela já ligada continua conectada.

| Tela do PC | Primeira imagem do `ddagrab` |
| --- | --- |
| Apagada | nenhuma em 8 s (5 de 5 tentativas) |
| Acesa | 0,2 a 0,3 s (2 de 2) |

Mexer no mouse ou no teclado acende a tela, então quem está no PC não deve encontrar a falha. Ela pode aparecer se o cabo reconectar com o PC sem uso.

## Atraso

Pendente: 5 fotos por celular. Metas: até 80 ms no A54 e até 120 ms no A12.

## Tamanho do texto

Pendente: confirmar se está confortável em cada celular.
