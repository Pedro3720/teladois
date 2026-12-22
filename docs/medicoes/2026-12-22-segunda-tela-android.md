# Segunda tela nos Androids (Etapa 7b, parte 2), 22/12/2026

Plano: `docs/superpowers/plans/2026-12-21-etapa-7b2-segunda-tela-android.md`. App na versão 3 (0.3.0). Registros brutos, fora do git: `builds/`.

## Fluidez

Meta: média de pelo menos 55 imagens por segundo na tela, um celular por vez. "Na tela" conta as imagens que o Android informou ter mostrado.

| Celular | Situação | Duração | Enviadas | Na tela | Pior 5% | Mínimo | Puladas |
| --- | --- | --- | --- | --- | --- | --- | --- |
| Galaxy A12 (1334x600) | Vídeo a 60 | 293 s | 60,6 | 60,6 | 60 | 54 | 0 |
| Galaxy A12 | Sem vídeo de teste | 17 s | - | 60,2 | - | 58 | - |
| Galaxy A54 (1338x618) | Vídeo a 60 | 104 s | 60,5 | 60,5 | 60 | 58 | 1 |
| Galaxy A54 | Vídeo a 30 | 19 s | 60,5 | 60,6 | 56 | 56 | 3 |
| Galaxy A54 | Sem vídeo de teste | 22 s | 60,3 | 59,4 | 56 | 55 | 29 |

- Os dois passam da meta. Tempo médio no celular, de receber a decodificar: 14 a 16 ms.
- O teste de 5 minutos seguidos no A54 **não foi concluído**: outro programa abriu o Chrome no celular por adb aos 104 segundos, e a segunda tela fechou, como previsto quando o app sai da frente.
- Sem o vídeo de teste, o envio do PC fica irregular (53 a 65 por segundo, contra 59 a 63 com ele). No A54 as imagens às vezes chegam juntas e cerca de 2% são puladas; no A12 isso não aconteceu.
- A 30 quadros o PC continua enviando 60 por segundo, repetindo imagens.

## Testes de uso

| Teste | Resultado |
| --- | --- |
| 1. Atualizar o app pelo menu | Passou nos dois |
| 2. Ligar o A54 e usar o monitor | Passou |
| 3. Trocar do A54 para o A12 | Passou |
| 4. Tirar e recolocar o cabo | Pendente |
| 5. Fechar o app no celular e reabrir pelo menu | Pendente |
| 6. Ligar com o celular bloqueado | Parcial: pede para desbloquear e desiste em 20 s. Falta desbloquear durante a espera |
| 7. Webcam pela Central no outro celular | Pendente |
| 8. Sair sem sobrar monitor virtual | Pendente |

Os seriais dos dois celulares não aparecem no registro desde a abertura desta versão.

## Atraso

Pendente: 5 fotos por celular. Metas: até 80 ms no A54 e até 120 ms no A12.

## Tamanho do texto

Pendente: confirmar se está confortável em cada celular.
