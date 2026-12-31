namespace Parking.Infrastructure.Data.Seed;

/// <summary>Item fictício de cardápio do seed (preço 0 = "consultar";
/// StockQuantity finito só no catálogo da perfumaria — 0 = esgotado).</summary>
internal record DemoMenuItem(string Name, string? Description, decimal Price,
    bool Featured = false, bool Available = true, bool Photo = false,
    int DurationMinutes = 30, int? StockQuantity = null);

/// <summary>Categoria fictícia de cardápio do seed, com os itens na ordem.</summary>
internal record DemoMenuCategory(string Name, DemoMenuItem[] Items);

/// <summary>
/// Cardápios fictícios completos dos 6 quiosques, 6 bares, 2 pizzarias,
/// 2 cafés, 2 sorveterias e 2 padarias de exemplo, mais as listas de
/// serviços dos 2 estúdios de beleza e os catálogos de produtos das
/// 2 perfumarias (mesma estrutura de categorias/itens; na perfumaria
/// com estoque finito variado, um esgotado e um "consultar"),
/// combinando com o perfil
/// de cada um (descrição, etiquetas e faixa de preço do
/// <see cref="DemoDataSeeder"/>). Nomes, descrições e
/// preços inventados em português; 9–17 itens por local, 2–3 destaques,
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
            // ----- Pizzarias -----

            ["Pizzaria Forno Alto Exemplo"] =
            [
                new("Pizzas clássicas",
                [
                    new("Margherita", "Molho de tomate, muçarela de búfala e manjericão fresco.", 59.90m, Featured: true, Photo: true),
                    new("Calabresa", "Calabresa fatiada, cebola roxa e orégano.", 64.90m, Photo: true),
                    new("Portuguesa", "Presunto, ovo, cebola, ervilha e muçarela.", 69.90m),
                    new("Quatro queijos", "Muçarela, gorgonzola, parmesão e catupiry.", 72.90m, Available: false),
                ]),
                new("Pizzas especiais",
                [
                    new("Burrata com presunto parma", "Burrata cremosa, parma e rúcula sobre a massa do forno a lenha.", 84.90m, Featured: true, Photo: true),
                    new("Camarão com catupiry", "Camarões salteados e catupiry original.", 89.90m),
                    new("Vegetariana da casa", "Abobrinha, berinjela, pimentão e cogumelos grelhados.", 66.90m),
                ]),
                new("Rodízio",
                [
                    new("Rodízio completo", "Pizzas salgadas e doces à vontade, de terça a quinta no salão.", 79.90m, Featured: true),
                    new("Rodízio kids", "Para crianças de 5 a 10 anos, acompanhadas de um adulto no rodízio.", 39.90m),
                ]),
                new("Bebidas",
                [
                    new("Refrigerante 2 litros", "Para dividir na mesa ou no delivery.", 16.00m),
                    new("Suco natural de laranja", "Jarra de 1 litro.", 24.00m),
                    new("Cerveja long neck", "Gelada, servida com balde de gelo.", 13.00m),
                ]),
                new("Pizzas doces",
                [
                    new("Chocolate com morango", "Chocolate ao leite e morangos frescos.", 54.90m, Photo: true),
                    new("Banana com canela", "Banana, açúcar e canela sobre muçarela.", 49.90m),
                ]),
            ],

            ["Pizzaria Bairro & Massa Exemplo"] =
            [
                new("Pizzas",
                [
                    new("Muçarela", "Molho da casa e muçarela generosa na massa fina.", 44.90m, Photo: true),
                    new("Calabresa acebolada", "A queridinha do delivery, com cebola dourada.", 49.90m, Featured: true, Photo: true),
                    new("Frango com catupiry", "Frango desfiado temperado e catupiry.", 54.90m),
                    new("Milho com bacon", "Milho verde, bacon crocante e muçarela.", 52.90m, Available: false),
                    new("Baiana", "Calabresa, pimenta, ovo e cebola. Apimentada na medida.", 51.90m),
                ]),
                new("Combos delivery",
                [
                    new("Combo família", "Duas pizzas grandes + refrigerante 2 litros.", 99.90m, Featured: true),
                    new("Combo casal", "Uma pizza grande + pizza doce pequena.", 79.90m),
                ]),
                new("Bebidas",
                [
                    new("Refrigerante lata", "350 ml, bem gelado.", 7.00m),
                    new("Refrigerante 2 litros", "Para a família toda.", 15.00m),
                    new("Suco de maracujá", "Garrafa de 1 litro.", 18.00m),
                ]),
                new("Sobremesas",
                [
                    new("Pizza doce de chocolate", "Pequena, para fechar a noite.", 34.90m),
                    new("Brownie da casa", "Com calda de chocolate.", 14.00m),
                ]),
            ],

            // ----- Cafés -----

            ["Café Maré Serena Exemplo"] =
            [
                new("Cafés",
                [
                    new("Espresso", "Blend da casa, extração dupla.", 9.00m),
                    new("Cappuccino", "Espresso, leite vaporizado e cacau.", 16.00m, Featured: true, Photo: true),
                    new("Latte", "Espresso com bastante leite cremoso.", 15.00m),
                    new("Coado V60", "Grão especial do mês, coado na hora.", 18.00m, Featured: true),
                    new("Mocha", "Espresso, chocolate e leite vaporizado.", 18.00m, Available: false),
                ]),
                new("Brunch e lanches",
                [
                    new("Pão de queijo", "Assado na hora, porção com 4 unidades.", 14.00m, Photo: true),
                    new("Toast de avocado com ovo", "Pão de fermentação natural, avocado e ovo pochê.", 28.00m, Featured: true, Photo: true),
                    new("Croissant de presunto e queijo", "Massa folhada amanteigada.", 19.00m),
                    new("Bolo de cenoura com chocolate", "Fatia generosa, receita da casa.", 15.00m),
                ]),
                new("Bebidas geladas",
                [
                    new("Iced latte", "Espresso, leite gelado e gelo.", 17.00m),
                    new("Suco natural de laranja", "400 ml, feito na hora.", 14.00m),
                    new("Chá gelado de hibisco", "Com limão e hortelã.", 12.00m),
                ]),
                new("Doces",
                [
                    new("Cheesecake de frutas vermelhas", "Com calda fresca da casa.", 22.00m),
                    new("Cookie de chocolate", "Crocante por fora, macio por dentro.", 10.00m),
                ]),
            ],

            ["Café Esquina do Centro Exemplo"] =
            [
                new("Cafés",
                [
                    new("Café coado", "Passado na hora, xícara de 200 ml.", 8.00m, Featured: true, Photo: true),
                    new("Espresso", "Curto ou longo, como preferir.", 8.00m),
                    new("Café com leite", "Metade café, metade leite vaporizado.", 11.00m),
                    new("Cappuccino com canela", "Clássico da esquina, com espuma cremosa.", 14.00m, Featured: true),
                ]),
                new("Salgados",
                [
                    new("Pão de queijo", "Unidade grande, assado de hora em hora.", 7.00m, Photo: true),
                    new("Misto quente", "Presunto e queijo no pão de forma tostado.", 15.00m),
                    new("Coxinha de frango", "Massa macia e recheio cremoso.", 10.00m, Available: false),
                    new("Empada de palmito", "Massa que derrete na boca.", 11.00m),
                ]),
                new("Doces",
                [
                    new("Bolo de fubá com goiabada", "Fatia do bolo do dia.", 12.00m),
                    new("Pudim de leite", "Com calda de caramelo.", 13.00m),
                ]),
                new("Bebidas",
                [
                    new("Suco natural de laranja", "400 ml.", 12.00m),
                    new("Vitamina de banana", "Leite, banana e aveia.", 14.00m),
                    new("Água mineral", "500 ml, com ou sem gás.", 6.00m),
                ]),
            ],

            // ----- Estúdios de beleza (lista de serviços) -----

            ["Estúdio Beleza Serena Exemplo"] =
            [
                new("Cabelo",
                [
                    new("Corte feminino", "Consulta, lavagem, corte e finalização.", 90.00m, Featured: true, Photo: true, DurationMinutes: 60),
                    new("Escova modelada", "Lavagem e escova com acabamento de salão.", 70.00m, DurationMinutes: 45),
                    new("Coloração completa", "Preço conforme o comprimento e a técnica.", 0m, Featured: true, DurationMinutes: 120),
                    new("Hidratação profunda", "Reconstrução com máscara profissional.", 120.00m, DurationMinutes: 60),
                ]),
                new("Unhas",
                [
                    new("Manicure", "Cutilagem, esmaltação e hidratação das mãos.", 45.00m, Photo: true, DurationMinutes: 45),
                    new("Pedicure", "Cuidado completo dos pés com esmaltação.", 50.00m, DurationMinutes: 60),
                    new("Manicure + pedicure", "Combo completo com desconto.", 85.00m, Featured: true, DurationMinutes: 90),
                ]),
                new("Sobrancelhas e cílios",
                [
                    new("Design de sobrancelhas", "Mapeamento e modelagem com pinça e linha.", 55.00m, DurationMinutes: 30),
                    new("Design com henna", "Modelagem com preenchimento temporário.", 75.00m, DurationMinutes: 45),
                    new("Extensão de cílios", "Fio a fio, efeito natural.", 180.00m, Available: false, DurationMinutes: 120),
                ]),
            ],

            ["Estúdio Unha & Brilho Exemplo"] =
            [
                new("Unhas",
                [
                    new("Manicure", "Cutilagem e esmaltação com esmalte comum.", 35.00m, Featured: true, Photo: true, DurationMinutes: 45),
                    new("Pedicure", "Cuidado dos pés com esmaltação.", 40.00m, DurationMinutes: 60),
                    new("Manicure + pedicure", "Combo da semana com desconto.", 65.00m, Featured: true, DurationMinutes: 90),
                    new("Alongamento em gel", "Alongamento com esmaltação em gel inclusa.", 140.00m, DurationMinutes: 120),
                    new("Esmaltação em gel", "Durabilidade de até 3 semanas.", 70.00m, Available: false, DurationMinutes: 60),
                ]),
                new("Sobrancelhas",
                [
                    new("Design de sobrancelhas", "Modelagem conforme o formato do rosto.", 45.00m, Photo: true, DurationMinutes: 30),
                    new("Design com henna", "Preenchimento temporário com henna natural.", 60.00m, DurationMinutes: 45),
                ]),
                new("Cuidados",
                [
                    new("Spa dos pés", "Escalda-pés, esfoliação e hidratação profunda.", 60.00m, DurationMinutes: 45),
                    new("Hidratação das mãos", "Máscara nutritiva e massagem relaxante.", 40.00m, DurationMinutes: 30),
                ]),
            ],

            // ----- Sorveterias -----

            ["Sorveteria Gelato da Orla Exemplo"] =
            [
                new("Self-service",
                [
                    new("Self-service por peso (100 g)", "Monte seu pote com os sabores do dia e os acompanhamentos da bancada.", 9.90m, Featured: true, Photo: true),
                    new("Casquinha artesanal", "Casquinha crocante feita na casa, para acompanhar o self-service.", 4.00m),
                ]),
                new("Gelatos",
                [
                    new("Bola de gelato artesanal", "Sabores da estação: pistache, manga, coco queimado e chocolate belga.", 14.00m, Featured: true, Photo: true),
                    new("Copo duplo", "Duas bolas a escolher, com calda da casa.", 24.00m),
                    new("Pote para levar 500 ml", "Até dois sabores, para a família toda.", 42.00m),
                ]),
                new("Açaí",
                [
                    new("Açaí tradicional 400 ml", "Batido com banana e xarope de guaraná, granola por cima.", 26.00m, Featured: true, Photo: true),
                    new("Açaí zero açúcar 400 ml", "Batido com banana, sem xarope; acompanha morango e granola.", 28.00m),
                    new("Barca de açaí para dois", "Com frutas da estação, leite ninho e paçoca.", 49.90m, Available: false),
                ]),
                new("Milk-shakes e bebidas",
                [
                    new("Milk-shake de chocolate", "Com sorvete da casa e calda de chocolate, 400 ml.", 22.00m),
                    new("Suco natural de maracujá", "Feito na hora, 400 ml.", 13.00m),
                    new("Água mineral", "500 ml, com ou sem gás.", 6.00m),
                ]),
            ],

            ["Sorveteria Doce Maré Exemplo"] =
            [
                new("Sorvetes",
                [
                    new("Bola no copinho", "Sabores clássicos: creme, chocolate, morango e flocos.", 10.00m, Featured: true, Photo: true),
                    new("Casquinha dupla", "Duas bolas na casquinha crocante.", 17.00m),
                    new("Sundae da casa", "Sorvete de creme, calda quente e castanha picada.", 19.90m, Photo: true),
                    new("Picolé artesanal", "Frutas da estação, sem corante.", 8.00m),
                ]),
                new("Açaí",
                [
                    new("Açaí 300 ml", "Monte com até três acompanhamentos.", 21.00m, Featured: true),
                    new("Açaí 500 ml", "Monte com até cinco acompanhamentos.", 29.00m),
                    new("Açaí com cupuaçu 400 ml", "Metade açaí, metade cupuaçu, com granola.", 27.00m, Available: false),
                ]),
                new("Para levar",
                [
                    new("Pote 1 litro", "Até três sabores, ideal para o fim de semana.", 54.00m),
                    new("Bolo de sorvete (fatia)", "Camadas de sorvete e bolo de chocolate.", 16.00m),
                ]),
                new("Bebidas",
                [
                    new("Milk-shake de morango", "Com morango fresco, 400 ml.", 20.00m),
                    new("Refrigerante lata", "350 ml, gelado.", 7.00m),
                ]),
            ],


            // ----- Padarias -----

            ["Padaria Pão da Orla Exemplo"] =
            [
                new("Pães",
                [
                    new("Pão francês (unidade)", "Sai do forno ao longo do dia, casca crocante.", 1.20m, Featured: true, Photo: true),
                    new("Pão de fermentação natural 500 g", "Fermentação lenta de 24 horas, miolo macio.", 18.00m, Featured: true),
                    new("Pão de queijo (unidade)", "Queijo meia-cura, assado na hora.", 4.50m),
                    new("Baguete artesanal", "Para acompanhar sopas e tábuas de frios.", 9.00m),
                ]),
                new("Café da manhã",
                [
                    new("Café da manhã completo", "Pães da casa, frios, frutas, suco natural e café coado.", 34.90m, Featured: true, Photo: true),
                    new("Misto quente no pão francês", "Presunto e queijo prensados na chapa.", 14.00m),
                    new("Café coado", "Passado na hora, xícara de 200 ml.", 7.00m),
                    new("Suco natural de laranja", "Feito na hora, 400 ml.", 12.00m),
                ]),
                new("Salgados e doces",
                [
                    new("Coxinha de frango", "Massa de batata, frango desfiado temperado.", 9.50m, Photo: true),
                    new("Bolo de cenoura com chocolate (fatia)", "Cobertura generosa de chocolate meio amargo.", 11.00m, Featured: true),
                    new("Sonho de creme", "Recheio de creme de baunilha, açúcar por cima.", 8.50m),
                ]),
                new("Encomendas",
                [
                    new("Bolo de aniversário (kg)", "Sabores clássicos, encomenda com 48 horas de antecedência.", 85.00m),
                    new("Kit festa salgados (cento)", "Coxinha, bolinha de queijo e risoles assados.", 120.00m, Available: false),
                ]),
            ],

            ["Padaria Trigo & Maré Exemplo"] =
            [
                new("Pães",
                [
                    new("Pão francês (unidade)", "Fornadas de manhã e no fim da tarde.", 1.10m, Featured: true, Photo: true),
                    new("Pão integral com grãos 400 g", "Linhaça, girassol e aveia na massa.", 14.50m),
                    new("Croissant de manteiga", "Folhado artesanal, dourado na hora.", 10.00m, Featured: true),
                ]),
                new("Café da manhã",
                [
                    new("Combo café + pão na chapa", "Café coado e pão francês com manteiga na chapa.", 13.90m, Featured: true, Photo: true),
                    new("Tapioca de queijo coalho", "Feita na hora, com manteiga de garrafa.", 16.00m),
                    new("Café com leite", "Metade café, metade leite vaporizado.", 10.00m),
                ]),
                new("Doces e encomendas",
                [
                    new("Bolo de fubá com goiabada (fatia)", "Receita da casa, goiabada cascão.", 9.00m),
                    new("Bolo de aniversário (kg)", "Encomenda com 48 horas, vários recheios.", 80.00m),
                    new("Torta de limão (fatia)", "Base crocante e merengue maçaricado.", 13.00m, Available: false),
                ]),
            ],

            // ----- Perfumarias (catálogo de produtos) -----

            ["Perfumaria Essência da Orla Exemplo"] =
            [
                new("Perfumes",
                [
                    new("Perfume Brisa do Mar 100 ml", "Fragrância cítrica e fresca, notas de bergamota e sal marinho. Tester na loja.", 289.90m, Featured: true, Photo: true, StockQuantity: 14),
                    new("Perfume Flor de Laranjeira 75 ml", "Floral leve para o dia a dia, fixação moderada.", 219.90m, Photo: true, StockQuantity: 9),
                    new("Perfume Noite de Âmbar 100 ml", "Amadeirado intenso para a noite, notas de âmbar e baunilha.", 349.90m, Featured: true, StockQuantity: 0),
                    new("Perfume importado sob encomenda", "Encomendamos a fragrância que você procura; prazo e preço na loja.", 0m),
                ]),
                new("Cuidados",
                [
                    new("Hidratante corporal 400 ml", "Hidratação intensa com manteiga de karité.", 79.90m, StockQuantity: 32),
                    new("Óleo corporal perfumado 200 ml", "Pós-banho com a mesma fragrância da linha Brisa do Mar.", 64.90m, StockQuantity: 3),
                    new("Sabonete líquido 250 ml", "Limpeza suave, pH neutro.", 39.90m),
                ]),
                new("Kits e presentes",
                [
                    new("Kit presente Brisa do Mar", "Perfume 50 ml + hidratante, com embalagem para presente inclusa.", 199.90m, Featured: true, Photo: true, StockQuantity: 7),
                    new("Miniatura 15 ml para bolsa", "Versão de bolsa das fragrâncias da casa.", 59.90m, StockQuantity: 25),
                ]),
            ],

            ["Perfumaria Jardim & Maré Exemplo"] =
            [
                new("Perfumes",
                [
                    new("Perfume Jardim de Jasmim 100 ml", "Floral branco delicado, notas de jasmim e pera. Amostra grátis na loja.", 249.90m, Featured: true, Photo: true, StockQuantity: 11),
                    new("Perfume Madeira Serena 100 ml", "Amadeirado seco com toque de couro, unissex.", 299.90m, StockQuantity: 6),
                    new("Colônia Água de Coco 200 ml", "Refrescante para depois da praia, reaplicação ao longo do dia.", 89.90m, StockQuantity: 0),
                    new("Edição limitada da estação", "Lançamento em quantidade pequena; preço e disponibilidade na loja.", 0m),
                ]),
                new("Banho e corpo",
                [
                    new("Creme para as mãos 75 g", "Absorção rápida, fragrância de jasmim.", 44.90m, StockQuantity: 40),
                    new("Esfoliante corporal 300 g", "Açúcar e óleo de amêndoas.", 69.90m, StockQuantity: 2),
                ]),
                new("Presentes",
                [
                    new("Caixa presente Jardim", "Colônia 50 ml + creme para as mãos, embalagem para presente inclusa.", 159.90m, Featured: true, Photo: true, StockQuantity: 8),
                    new("Vela aromática 180 g", "Cera vegetal, fragrância de jasmim e baunilha.", 74.90m),
                ]),
            ],

        };
}
