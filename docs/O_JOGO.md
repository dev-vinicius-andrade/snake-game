# Vue.JSnake: o jogo

Jogo de cobra multijogador em pixel art, em tempo real, no navegador. Coma, cresça, atire e sobreviva em salas com até 30 cobras.
Diferencial: dá para jogar com os olhos e o rosto, pela câmera.

## Como se joga

- **Comer faz crescer.** A cobra cresce até 192 segmentos (metade da largura do mapa). Depois disso, mais massa a deixa mais larga
  (até 6 vezes) e mais resistente.
- **A massa é o recurso.** Acelerar e atirar gastam o que você comeu, então a cobra encolhe ao usar. Cada tiro custa 1 de massa, ou meio por cento da massa da cobra quando ela é grande (um tiro duplo ou triplo paga cada tiro, e a cobra só dispara os tiros que consegue pagar). Metade da massa que a aceleração gasta fica no chão, atrás da cauda, como comida na cor da cobra.
- **Bater a cabeça no corpo de outra cobra mata.** Quem morre deixa sua massa no chão para os outros.
- **Tiros têm alcance** (cerca de uma tela) e param na primeira parte da cobra que tocam: o corpo protege a cabeça.
- **Sua massa é a sua vida.** Um tiro leva uma parte dela, e o que ele leva cai como comida onde acertou. Um tiro na cabeça leva cerca
  de três vezes mais que um no corpo, e quem atira maior leva mais. Quando a massa acaba, a cobra morre. Comer é ganhar vida.
- **Uma cobra grande não acaba com uma pequena num tiro só**, a não ser que ela tenha muito pouca massa: um tiro leva no máximo 20% da
  massa no corpo e 60% na cabeça (e no mínimo 3 e 10).
- **Na tela:** a barra de vida fica embaixo, no meio, logo acima das vantagens, com a massa ao lado. No canto de cima, à esquerda, sob a
  pontuação, ficam os totais desta vida: cobras mortas, torretas derrubadas, cofres abertos, prêmios pegos e recompensas recebidas. Cada um
  só aparece depois de passar de zero, e toda vida nova começa limpa.
- **Controles:** teclado, mira com mouse, toque no celular, controle e olhos ou rosto pela câmera. Na página "Como você joga" (no lobby) você escolhe de uma vez como conduz a cobra, o som e o que aparece na tela, e com uma conta isso acompanha você em outros aparelhos.
- **Minimapa:** um mapa pequeno no canto da tela mostra você, a tela, a zona segura, a torreta, o cofre, o prêmio, a cobra procurada
  e onde estão as outras cobras (pontos iguais, sem nome nem tamanho, só "mais ou menos ali"). A tecla **M** liga e desliga.

## Vantagens durante a partida (perks)

Ganhas comendo, dentro de cada vida, com níveis que as fortalecem:

| Grupo | Vantagens |
| --- | --- |
| Tiro | tiro duplo e triplo, rajada, tiro rápido, recarga rápida, tiro automático, mira firme |
| Movimento | mais velocidade no impulso, impulso que rende mais |
| Defesa | armadura, regeneração, resistência a eventos, segunda chance (uma vida extra) |
| Coleta | ímã de comida, saque (parte da massa de quem você mata) |
| Habilidades com recarga | arrancada, escudo, pulso de cura, aspirador de comida |
| Só por recompensa | tiro perfurante, que atravessa o corpo e ainda acerta a cabeça |

## Eventos e desafios da sala

- **Tempestade de raios e meteoros:** áreas marcadas no chão um instante antes do impacto.
- **Torreta:** um chefe fixo que atira em várias direções; quem dá o último tiro leva a recompensa.
- **Zona segura que encolhe:** fique dentro até o fim.
- **Cofre:** aparece em campo aberto e todos podem atirar nele. Quem dá o último tiro leva o prêmio, e cada cobra que ajudou a abrir
  leva uma parte de um pote de massa, conforme o dano que causou.
- **Recompensa por cabeça:** uma cobra fica marcada; quem a mata recebe o prêmio.
- **Chuva de frutas, campo minado e sugar rush** (impulso grátis por um tempo).
- **Prêmios no mapa:** dão vantagens e recompensas a quem pegar.

## Salas

- **Salas abertas:** entre e jogue, a sala nunca fica vazia.
- **Salas privadas:** crie uma, convide por código ou link e escolha quais vantagens, prêmios e eventos valem nela, e quanto as
  habilidades valem (nada, metade ou tudo).
- **Caiu a conexão ou o servidor reiniciou?** Sua cobra espera 10 segundos no mapa (ainda pode morrer) e depois fica guardada: ao voltar
  você continua com os mesmos pontos e poderes.
- **Precisa sair?** "Dar um tempo" (ou a tecla P) guarda sua cobra por um dia, depois de 10 segundos no mapa em que ela ainda pode levar tiro.

## Conta, progresso e reconhecimento

Dá para jogar como convidado. Com conta, tudo abaixo passa a contar.

- **Estatísticas** de todas as suas vidas: abates, comida, maior pontuação, tempo vivo, tiros certeiros e mais.
- **Conquistas:** 92, em faixas de dificuldade: comum, incomum, rara, épica e lendária. Acima delas, as **únicas**, que só um jogador
  detém por vez.
  - Exemplos difíceis: 10 abates em 30 segundos, 10 torretas em uma vida, ficar vivo por 1 hora.
- **Insígnia:** a conquista mais valiosa que você tem aparece ao lado do seu nome, na cor da faixa dela.
- **Página de insígnias:** todas as que existem, como ganhar cada uma e quais você já tem.
- **Experiência e níveis:** cada vida dá experiência; os níveis vão até 30 e aparecem no perfil e nos rankings.
- **Árvore de habilidades:** cada nível acima do primeiro dá um ponto para gastar em bônus pequenos e permanentes, em três ramos: tiro
  (mira mais firme, recarga, alcance com limite), corpo (armadura, cura, resistência a eventos) e coleta (ímã, fôlego no impulso, saque).
  Cada habilidade tem até 5 graus; dá para pegar todos os pontos de volta de graça. **As habilidades valem em todas as salas**; só o
  anfitrião de uma sala privada pode reduzi-las pela metade ou desligá-las naquela sala.
- **Rankings:** de todos os tempos e do dia, mais o ranking da sala com a sua posição sempre visível.
- **Páginas de jogadores:** perfil público de cada um, com pontuação e conquistas.

## Moedas e cosméticos

- **Moedas** vêm de jogar bem: tamanho alcançado, abates, feitos em eventos, comida e tempo vivo. Conquistas e a primeira boa vida do
  dia dão bônus. Morrer sem ter feito nada não dá moedas. Não se compra moeda.
- **Loja**, só visual, nunca muda as regras:

| Tipo | O que muda | Quem vê |
| --- | --- | --- |
| Skins | cores do corpo: lisas, listradas, em degradê ou com cores que correm pelo corpo | todos |
| Brilhos | luz ao redor da cobra | todos |
| Olhos | cores e formatos, como ciclope e visor | todos |
| Rastros | blocos que se apagam atrás da cauda, mais longos no impulso | todos |
| Explosões | faíscas no ponto em que a cobra morre | todos |
| Fundos | o chão da sala | só você |
| Músicas | a trilha que toca enquanto você joga, feita de notas (calma, divertida, acelerada, tensa, sombria) | só você |
| Sons de comer | o som de cada fruta que você come | só você |
| Sons de abate | o som de quando você derrota outra cobra | só você |

- **Oferta do dia** com desconto.
- **Itens de conquista:** alguns cosméticos não se compram, vêm com uma conquista.

## Em preparação

- **Itens diários:** cosméticos novos todos os dias por tempo limitado, e peças únicas com um só dono.
- **Salas mais difíceis**, com exigência de nível e recompensas melhores.
- **Modo sobrevivência:** ondas de inimigos vindo na sua direção.

## Também

- Efeitos sonoros com volume ajustável.
- Português e inglês.
- Funciona em computador e celular.
