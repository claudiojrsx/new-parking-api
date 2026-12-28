namespace Parking.Infrastructure.Data.Seed;

/// <summary>Item fictício de cardápio do seed (preço 0 = "consultar").</summary>
internal record DemoMenuItem(string Name, string? Description, decimal Price,
    bool Featured = false, bool Available = true, bool Photo = false);

/// <summary>Categoria fictícia de cardápio do seed, com os itens na ordem.</summary>
internal record DemoMenuCategory(string Name, DemoMenuItem[] Items);

/// <summary>
/// Cardápios fictícios completos dos 6 quiosques e 6 bares de exemplo,
/// combinando com o perfil de cada um (descrição, etiquetas e faixa de
/// preço do <see cref="DemoDataSeeder"/>): quiosque barato de água de
/// coco e milho, quiosque sofisticado de frutos do mar, bar raiz de
/// cerveja de garrafa, bar de drinks autorais etc. Nomes, descrições e
/// preços inventados em português; 12–17 itens por local, 2–3 destaques,
/// um esgotado em alguns e um "consultar" (preço 0) onde faz sentido
/// (peixe do dia, lagosta). A chave é o nome do local de exemplo — o
/// seeder só gera onde ainda não houver cardápio nenhum, então rodar de
/// novo não duplica nem toca em cardápio editado.
/// </summary>
internal static class DemoMenus
{
    public static readonly IReadOnlyDictionary<string, DemoMenuCategory[]> ByLotName =
        new Dictionary<string, DemoMenuCategory[]>
        {
            // ----- Quiosques de praia -----

            ["Quiosque Brisa Serena Exemplo"] =
            [
                new("Porções",
                [
                    new("Porção de camarão empanado", "Camarão crocante com molho tártaro e limão. Serve 2 pessoas.", 89.90m, Featured: true, Photo: true),
                    new("Isca de peixe", "Tiras de peixe branco empanadas, com molho de ervas.", 64.90m, Photo: true),
                    new("Lula à dorê", "Anéis de lula dourados com aioli de limão siciliano.", 72.90m, Available: false),
                    new("Batata frita com cheddar e bacon", "Porção grande para dividir na mesa.", 44.90m),
                ]),
                new("Pratos",
                [
                    new("Peixe grelhado com arroz e pirão", "Filé do dia grelhado, arroz branco, pirão e salada.", 79.90m, Featured: true, Photo: true),
                    new("Moqueca de peixe para dois", "Moqueca capixaba com arroz, pirão e farofa de dendê.", 149.90m),
                    new("Risoto de frutos do mar", "Arroz arbóreo, camarão, lula e mexilhão.", 94.90m),
                ]),
                new("Bebidas",
                [
                    new("Água de coco gelada", "Coco verde aberto na hora, 500 ml.", 12.00m),
                    new("Suco natural de laranja", "Feito na hora, 400 ml.", 14.00m),
                    new("Refrigerante lata", "Coca, guaraná ou soda, 350 ml.", 8.00m),
                    new("Cerveja long neck", "Gelada, servida com balde de gelo.", 13.00m),
                ]),
                new("Drinks",
                [
                    new("Caipirinha de limão", "Cachaça artesanal, limão taiti e açúcar.", 28.00m, Featured: true, Photo: true),
                    new("Caipiroska de morango", "Vodka, morangos frescos e hortelã.", 32.00m),
                    new("Gin tônica clássico", "Gin, água tônica e zimbro.", 36.00m),
                ]),
                new("Sobremesas",
                [
                    new("Pudim de leite condensado", "Receita da casa, com calda de caramelo.", 18.00m),
                    new("Sorvete artesanal", "Dois sabores a escolher: coco, manga ou chocolate.", 16.00m),
                ]),
            ],

            ["Quiosque Maré Baixa Exemplo"] =
            [
                new("Lanches",
                [
                    new("Milho verde cozido", "Espiga grande com manteiga e sal.", 10.00m, Featured: true, Photo: true),
                    new("Pastel de queijo", "Frito na hora, massa crocante.", 12.00m, Available: false),
                    new("Pastel de carne", "Carne moída temperada com cheiro-verde.", 13.00m),
                    new("Sanduíche natural de frango", "Pão integral, frango desfiado e cenoura.", 16.00m),
                ]),
                new("Porções",
                [
                    new("Batata frita", "Porção média com sal grosso.", 24.90m, Photo: true),
                    new("Mandioca frita", "Mandioca macia por dentro, crocante por fora.", 26.90m),
                    new("Queijo coalho na brasa", "Espetinho com melado de cana.", 18.00m),
                ]),
                new("Bebidas",
                [
                    new("Água de coco gelada", "Coco verde aberto na hora.", 10.00m, Featured: true, Photo: true),
                    new("Caldo de cana", "Moído na hora, 400 ml, com limão se quiser.", 9.00m),
                    new("Suco de maracujá", "Natural, 400 ml.", 12.00m),
                    new("Refrigerante lata", "350 ml, bem gelado.", 7.00m),
                ]),
                new("Sobremesas",
                [
                    new("Açaí no copo 300 ml", "Com banana e granola.", 18.00m),
                    new("Picolé de frutas", "Manga, limão ou coco.", 6.00m),
                ]),
            ],

            ["Quiosque Pôr do Sol Exemplo"] =
            [
                new("Porções",
                [
                    new("Casquinha de siri", "Siri desfiado gratinado com farofa crocante. Unidade.", 34.90m, Featured: true, Photo: true),
                    new("Bolinho de bacalhau", "Seis unidades com aioli de alho.", 48.90m),
                    new("Camarão alho e óleo", "Camarão salteado com alho dourado e salsinha.", 96.90m, Photo: true),
                    new("Polvo grelhado", "Tentáculos macios com batatas ao murro.", 118.90m, Available: false),
                ]),
                new("Pratos",
                [
                    new("Peixe do dia inteiro", "Peixe fresco da feira, grelhado na brasa. Preço por peso.", 0m, Featured: true),
                    new("Moqueca baiana para dois", "Peixe e camarão no leite de coco e dendê, com arroz e pirão.", 169.90m, Photo: true),
                    new("Bobó de camarão", "Creme de mandioca com camarão e coentro.", 92.90m),
                    new("Filé de peixe à belle meunière", "Manteiga, alcaparras e champignon, com arroz de brócolis.", 88.90m),
                ]),
                new("Drinks",
                [
                    new("Caipirinha de caju", "Cachaça envelhecida e caju fresco.", 34.00m, Featured: true, Photo: true),
                    new("Aperol Spritz", "Aperol, espumante e água com gás.", 42.00m),
                    new("Mojito clássico", "Rum branco, hortelã e limão.", 36.00m),
                ]),
                new("Bebidas",
                [
                    new("Vinho branco gelado", "Taça de 150 ml, rótulo do dia.", 32.00m),
                    new("Suco natural de abacaxi com hortelã", "400 ml, feito na hora.", 16.00m),
                    new("Água mineral com gás", "500 ml.", 7.00m),
                ]),
                new("Sobremesas",
                [
                    new("Cocada mole com sorvete", "Cocada morna e sorvete de creme.", 24.00m),
                    new("Mousse de maracujá", "Com calda da fruta fresca.", 19.00m),
                ]),
            ],

            ["Quiosque Areia Fina Exemplo"] =
            [
                new("Lanches",
                [
                    new("Açaí na tigela 500 ml", "Com banana, morango, granola e leite ninho.", 28.00m, Featured: true, Photo: true),
                    new("Hambúrguer da casa", "Blend de 150 g, queijo, alface e tomate no brioche.", 34.90m, Photo: true),
                    new("Wrap de frango grelhado", "Tortilha, frango, alface e molho de iogurte.", 27.90m),
                    new("Misto quente", "Presunto e queijo no pão de forma tostado.", 16.00m),
                    new("Tapioca de queijo com tomate", "Massa fina, queijo coalho e orégano.", 18.00m, Available: false),
                ]),
                new("Porções",
                [
                    new("Batata frita com páprica", "Porção média, acompanha maionese da casa.", 27.90m),
                    new("Frango a passarinho", "Com alho frito e limão.", 46.90m),
                    new("Mini churros", "Doze unidades com doce de leite.", 22.00m),
                ]),
                new("Bebidas",
                [
                    new("Vitamina de banana", "Leite, banana e aveia, 400 ml.", 15.00m),
                    new("Suco natural de morango", "400 ml.", 16.00m, Featured: true),
                    new("Água de coco gelada", "Coco verde aberto na hora.", 11.00m),
                    new("Refrigerante lata", "350 ml.", 8.00m),
                ]),
                new("Sobremesas",
                [
                    new("Salada de frutas", "Frutas da estação com suco de laranja.", 17.00m),
                    new("Brownie com sorvete", "Brownie morno e sorvete de creme.", 24.00m, Photo: true),
                    new("Picolé artesanal", "Coco, manga ou chocolate.", 8.00m),
                ]),
            ],

            ["Quiosque Farol da Ponta Exemplo"] =
            [
                new("Porções",
                [
                    new("Ostras frescas", "Seis unidades com limão e vinagrete de chalota.", 84.90m, Featured: true, Photo: true),
                    new("Tartar de atum", "Atum fresco, avocado e gergelim, com torradas.", 72.90m, Photo: true),
                    new("Camarão crocante com aioli trufado", "Empanado no panko, molho de trufa negra.", 98.90m),
                ]),
                new("Pratos",
                [
                    new("Lagosta grelhada na manteiga de ervas", "Lagosta inteira, preço conforme o tamanho do dia.", 0m, Featured: true),
                    new("Risoto de camarão com limão siciliano", "Arroz arbóreo, camarão pistola e parmesão.", 124.90m, Photo: true),
                    new("Filé de robalo com legumes", "Robalo grelhado, legumes da estação e beurre blanc.", 118.90m),
                    new("Moqueca de frutos do mar para dois", "Camarão, lula, polvo e peixe, com arroz e pirão.", 219.90m, Available: false),
                ]),
                new("Drinks",
                [
                    new("Negroni autoral", "Gin, campari e vermute tinto, defumado na mesa.", 48.00m, Featured: true, Photo: true),
                    new("Gin tônica de frutas vermelhas", "Gin premium, tônica artesanal e frutas frescas.", 44.00m),
                    new("Caipirinha de maracujá com gengibre", "Cachaça premium e espuma de gengibre.", 38.00m),
                    new("Espumante brut", "Taça de 150 ml.", 36.00m),
                ]),
                new("Bebidas",
                [
                    new("Vinho branco reserva", "Taça de 150 ml.", 42.00m),
                    new("Água mineral premium", "Com ou sem gás, 750 ml.", 14.00m),
                    new("Suco natural de tangerina", "400 ml, feito na hora.", 18.00m),
                ]),
                new("Sobremesas",
                [
                    new("Crème brûlée de coco", "Casquinha de açúcar maçaricada na mesa.", 32.00m),
                    new("Torta de limão siciliano", "Com merengue italiano.", 28.00m),
                ]),
            ],

            ["Quiosque Vento Sul Exemplo"] =
            [
                new("Lanches",
                [
                    new("Pastel de camarão", "Camarão com catupiry, frito na hora.", 19.00m, Featured: true, Photo: true),
                    new("Pastel de queijo", "Muçarela derretendo, massa crocante.", 11.00m),
                    new("Pastel de carne com ovo", "Carne moída, ovo cozido e azeitona.", 14.00m),
                    new("Pastel de palmito", "Palmito pupunha refogado com cheiro-verde.", 15.00m),
                    new("Pastel de chocolate com banana", "Sobremesa em forma de pastel.", 13.00m, Available: false),
                ]),
                new("Porções",
                [
                    new("Batata frita", "Porção média com maionese temperada.", 23.90m),
                    new("Mandioca frita", "Com molho de pimenta da casa.", 25.90m),
                    new("Torresmo crocante", "Pururuca sequinha com limão.", 29.90m, Photo: true),
                ]),
                new("Bebidas",
                [
                    new("Caldo de cana com limão", "Moído na hora, 500 ml.", 10.00m, Featured: true, Photo: true),
                    new("Caldo de cana com gengibre", "500 ml, bem gelado.", 11.00m),
                    new("Suco natural de laranja", "400 ml.", 13.00m),
                    new("Refrigerante lata", "350 ml.", 7.00m),
                ]),
                new("Sobremesas",
                [
                    new("Açaí no copo 300 ml", "Com banana e granola.", 17.00m),
                ]),
            ],

            // ----- Bares -----

            ["Bar Esquina do Gonzaga Exemplo"] =
            [
                new("Petiscos",
                [
                    new("Bolinho de bacalhau", "Oito unidades com aioli de limão.", 46.90m, Featured: true, Photo: true),
                    new("Filé aperitivo com fritas", "Tiras de filé aceboladas com batata frita.", 74.90m, Photo: true),
                    new("Frango a passarinho", "Com alho frito e pimenta biquinho.", 52.90m),
                    new("Provolone à milanesa", "Com geleia de pimenta.", 42.90m),
                    new("Torresmo de barriga", "Crocante, com limão e pimenta da casa.", 44.90m, Available: false),
                ]),
                new("Lanches",
                [
                    new("Sanduíche de pernil", "Pernil desfiado, vinagrete e queijo no pão francês.", 32.90m),
                    new("Hambúrguer da esquina", "Blend de 180 g, cheddar e bacon no brioche.", 42.90m),
                    new("Beirute de rosbife", "Rosbife, queijo, ovo e salada no pão sírio.", 44.90m),
                ]),
                new("Bebidas",
                [
                    new("Chope pilsen 350 ml", "Tirado na hora, colarinho cremoso.", 14.00m, Featured: true, Photo: true),
                    new("Chope IPA 350 ml", "Artesanal da região, bem lupulado.", 19.00m),
                    new("Cerveja long neck", "Gelada, no balde com gelo.", 13.00m),
                    new("Refrigerante lata", "350 ml.", 8.00m),
                ]),
                new("Drinks",
                [
                    new("Caipirinha de limão", "Cachaça artesanal e limão taiti.", 29.00m, Featured: true),
                    new("Moscow mule", "Vodka, gengibre e espuma cítrica na caneca de cobre.", 38.00m),
                    new("Gin tônica", "Gin, tônica e zimbro.", 36.00m),
                ]),
            ],

            ["Bar Beco do Centro Exemplo"] =
            [
                new("Petiscos",
                [
                    new("Bolinho de carne seca", "Seis unidades com molho de pimenta.", 32.90m, Featured: true, Photo: true),
                    new("Torresmo pururuca", "Sequinho, com limão.", 28.90m),
                    new("Calabresa acebolada", "Com farofa e pão francês fatiado.", 36.90m),
                    new("Batata frita", "Porção média com maionese da casa.", 24.90m),
                    new("Amendoim torrado", "Porção para acompanhar a cerveja.", 12.00m),
                ]),
                new("Lanches",
                [
                    new("Sanduíche de mortadela", "Mortadela fatiada na chapa com queijo, estilo mercadão.", 26.90m, Photo: true),
                    new("Bauru clássico", "Presunto, queijo, tomate e orégano no pão francês.", 22.90m),
                    new("Misto quente", "Presunto e queijo tostados.", 15.00m),
                ]),
                new("Bebidas",
                [
                    new("Cerveja de garrafa 600 ml", "Gelada de trincar, no isopor da mesa.", 16.00m, Featured: true, Photo: true),
                    new("Cachaça da casa", "Dose de 50 ml, envelhecida em carvalho.", 9.00m),
                    new("Batida de coco", "Cachaça, leite de coco e leite condensado.", 18.00m),
                    new("Refrigerante lata", "350 ml.", 7.00m),
                ]),
            ],

            ["Bar Quintal da Vila Exemplo"] =
            [
                new("Porções",
                [
                    new("Porção mista do quintal", "Frango a passarinho, calabresa e mandioca frita. Serve 3.", 79.90m, Featured: true, Photo: true),
                    new("Batata rústica com alecrim", "Com maionese de alho.", 34.90m),
                    new("Bolinho de mandioca com carne seca", "Oito unidades.", 42.90m),
                    new("Queijo coalho com melado", "Grelhado na brasa.", 36.90m, Available: false),
                ]),
                new("Pratos",
                [
                    new("Feijoada de sábado", "Completa, com couve, laranja e farofa. Serve 2.", 89.90m, Featured: true, Photo: true),
                    new("Parmegiana de filé", "Com arroz branco e fritas.", 64.90m),
                    new("Risoto de cogumelos", "Opção vegetariana da casa.", 54.90m),
                ]),
                new("Lanches",
                [
                    new("Hambúrguer do quintal", "Blend de 160 g, queijo prato e maionese defumada.", 39.90m),
                    new("Sanduíche de frango crocante", "Frango empanado, alface e molho ranch.", 34.90m),
                    new("Wrap vegetariano", "Legumes grelhados, homus e folhas verdes.", 29.90m),
                ]),
                new("Bebidas",
                [
                    new("Chope pilsen 350 ml", "Gelado, tirado na hora.", 13.00m, Featured: true),
                    new("Suco natural de laranja", "400 ml.", 13.00m),
                    new("Limonada suíça", "Com leite condensado e hortelã.", 15.00m),
                    new("Refrigerante lata", "350 ml.", 8.00m),
                ]),
                new("Sobremesas",
                [
                    new("Pudim de leite", "Com calda de caramelo.", 16.00m),
                    new("Petit gâteau", "Com sorvete de creme.", 26.00m, Photo: true),
                ]),
            ],

            ["Bar TV do Campo Exemplo"] =
            [
                new("Petiscos",
                [
                    new("Espetinho de carne", "Alcatra na brasa com farofa e vinagrete. Unidade.", 14.00m, Featured: true, Photo: true),
                    new("Espetinho de frango", "Com bacon e pimenta biquinho. Unidade.", 12.00m),
                    new("Espetinho de queijo coalho", "Com melado de cana. Unidade.", 12.00m),
                    new("Porção de fritas com cheddar", "Para dividir durante o jogo.", 36.90m, Photo: true),
                    new("Calabresa na brasa", "Com cebola e pão de alho.", 42.90m, Available: false),
                ]),
                new("Lanches",
                [
                    new("X-tudo do campo", "Hambúrguer, queijo, presunto, ovo, bacon e salada.", 36.90m),
                    new("Sanduíche de linguiça", "Linguiça artesanal, vinagrete e queijo no pão francês.", 28.90m),
                    new("Beirute de frango", "Frango desfiado, queijo e salada no pão sírio.", 32.90m),
                ]),
                new("Bebidas",
                [
                    new("Chope pilsen 500 ml", "Caneca gelada, ideal para o jogo.", 17.00m, Featured: true, Photo: true),
                    new("Cerveja de garrafa 600 ml", "No balde com gelo.", 17.00m),
                    new("Caipirinha de limão", "Cachaça e limão taiti.", 26.00m),
                    new("Refrigerante lata", "350 ml.", 8.00m),
                ]),
            ],

            ["Bar Noite da Encruzilhada Exemplo"] =
            [
                new("Petiscos",
                [
                    new("Dadinho de tapioca", "Com geleia de pimenta agridoce.", 36.90m, Featured: true, Photo: true),
                    new("Bolinho de risoto", "Arancini de queijo com aioli.", 38.90m),
                    new("Mini hambúrgueres", "Três unidades com cheddar e picles.", 44.90m),
                    new("Batata frita trufada", "Com parmesão e azeite trufado.", 39.90m, Available: false),
                ]),
                new("Drinks",
                [
                    new("Negroni clássico", "Gin, campari e vermute tinto.", 42.00m, Featured: true, Photo: true),
                    new("Old fashioned", "Bourbon, açúcar e bitter de laranja.", 44.00m),
                    new("Moscow mule", "Vodka, gengibre e espuma de limão.", 38.00m),
                    new("Aperol Spritz", "Aperol, espumante e água com gás.", 40.00m),
                    new("Caipirinha de frutas vermelhas", "Cachaça premium e frutas frescas.", 34.00m),
                ]),
                new("Bebidas",
                [
                    new("Chope artesanal 350 ml", "Rótulo rotativo da casa.", 18.00m, Featured: true),
                    new("Vinho tinto", "Taça de 150 ml.", 30.00m),
                    new("Água mineral com gás", "500 ml.", 7.00m),
                ]),
                new("Lanches",
                [
                    new("Sanduíche de pastrami", "Pastrami, queijo suíço e mostarda no pão de fermentação natural.", 46.90m),
                    new("Wrap de salmão defumado", "Cream cheese, rúcula e alcaparras.", 42.90m),
                ]),
            ],

            ["Bar Varanda Aparecida Exemplo"] =
            [
                new("Petiscos",
                [
                    new("Tábua de frios da varanda", "Queijos, embutidos, castanhas e geleia. Serve 2 a 3.", 98.90m, Featured: true, Photo: true),
                    new("Burrata com tomates confitados", "Com pesto de manjericão e torradas.", 58.90m, Photo: true),
                    new("Bolinho de bacalhau", "Oito unidades com aioli de limão siciliano.", 52.90m),
                    new("Carpaccio de filé", "Com rúcula, parmesão e alcaparras.", 56.90m),
                ]),
                new("Pratos",
                [
                    new("Filé ao molho de vinho tinto", "Com risoto de parmesão.", 94.90m, Featured: true, Photo: true),
                    new("Salmão grelhado", "Com legumes da estação e molho de maracujá.", 92.90m),
                    new("Risoto de cogumelos trufado", "Cogumelos frescos e azeite trufado.", 78.90m, Available: false),
                    new("Nhoque de batata ao sugo", "Massa artesanal e molho de tomate fresco.", 64.90m),
                ]),
                new("Drinks",
                [
                    new("Gin tônica autoral", "Gin premium, tônica artesanal e botânicos.", 46.00m, Featured: true, Photo: true),
                    new("Negroni envelhecido", "Descansado em barril de carvalho.", 48.00m),
                    new("Spritz de maracujá", "Espumante, maracujá e manjericão.", 42.00m),
                    new("Caipirinha de limão siciliano", "Cachaça premium e açúcar demerara.", 36.00m),
                ]),
                new("Bebidas",
                [
                    new("Vinho tinto reserva", "Taça de 150 ml.", 38.00m),
                    new("Espumante brut", "Taça de 150 ml.", 34.00m),
                    new("Suco natural de uva integral", "300 ml.", 16.00m),
                ]),
                new("Sobremesas",
                [
                    new("Cheesecake de frutas vermelhas", "Com calda fresca da casa.", 28.00m),
                    new("Tiramisù clássico", "Café, mascarpone e cacau.", 30.00m),
                ]),
            ],
        };
}
