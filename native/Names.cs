using System;
using System.Collections.Generic;

namespace FiveLeagues
{
    /// <summary>
    /// 全球姓名池。青年球员按俱乐部所在联赛取本地姓名，再混入南美/非洲/亚洲/欧洲其他地区，
    /// 球探和球探发现的苗子则按派遣区域取姓名，避免所有小将都是同一种名字。
    /// </summary>
    public static class NameGenerator
    {
        private static readonly Dictionary<string, string[]> First = new Dictionary<string, string[]>
        {
            { "england", new string[] { "James", "Harry", "Jack", "Oliver", "Charlie", "George", "Thomas", "Lewis", "Callum", "Ryan", "Connor", "Liam", "Mason", "Kyle", "Aaron", "Ethan", "Reece", "Tyler", "Alfie", "Owen" } },
            { "spain", new string[] { "Alejandro", "Daniel", "Pablo", "Sergio", "Carlos", "Javier", "Adrián", "Diego", "Mario", "Rubén", "Iván", "Álvaro", "Jorge", "Raúl", "Marcos", "Hugo", "Martín", "Lucas", "Bruno", "Aitor" } },
            { "italy", new string[] { "Marco", "Alessandro", "Lorenzo", "Matteo", "Andrea", "Francesco", "Luca", "Davide", "Simone", "Federico", "Riccardo", "Nicolò", "Pietro", "Tommaso", "Gabriele", "Stefano", "Michele", "Emanuele", "Fabio", "Daniele" } },
            { "germany", new string[] { "Lukas", "Jonas", "Leon", "Finn", "Max", "Felix", "Tim", "Niklas", "Julian", "Moritz", "Philipp", "David", "Tobias", "Fabian", "Simon", "Jan", "Erik", "Florian", "Nils", "Lennart" } },
            { "france", new string[] { "Antoine", "Lucas", "Hugo", "Théo", "Mathis", "Enzo", "Nathan", "Louis", "Gabriel", "Raphaël", "Arthur", "Jules", "Adam", "Maxime", "Quentin", "Clément", "Romain", "Killian", "Bastien", "Florian" } },
            { "brazil", new string[] { "Gabriel", "Lucas", "Matheus", "João", "Pedro", "Rafael", "Bruno", "Thiago", "Vinícius", "Éder", "Caio", "Danilo", "Felipe", "Rodrigo", "Wesley", "Igor" } },
            { "argentina", new string[] { "Lautaro", "Julián", "Nicolás", "Santiago", "Facundo", "Tomás", "Franco", "Emiliano", "Valentín", "Joaquín", "Matías", "Agustín", "Thiago", "Enzo", "Máximo", "Bautista" } },
            { "africa", new string[] { "Kwame", "Chidi", "Emeka", "Youssef", "Sadio", "Mohamed", "Ibrahim", "Samuel", "Victor", "Ademola", "Amadou", "Kofi", "Tunde", "Rachid", "Moussa", "Abdoulaye" } },
            { "asia", new string[] { "Takumi", "Sota", "Ren", "Haruto", "Min-jae", "Ji-ho", "Hyun-woo", "Daichi", "Riku", "Kaito", "Seung-min", "Jae-won", "Yuto", "Sho", "Tae-yang", "Jun-seo" } },
            { "portugal", new string[] { "João", "Diogo", "Rúben", "Tiago", "André", "Gonçalo", "Bernardo", "Miguel", "Rafael", "Nuno", "Tomás", "Francisco", "Afonso", "Duarte", "Vasco", "Henrique" } },
            { "netherlands", new string[] { "Daan", "Sven", "Lars", "Bram", "Jesse", "Ruben", "Thijs", "Mees", "Luuk", "Joris", "Koen", "Teun", "Wout", "Jelle", "Sander", "Noud" } }
        };

        private static readonly Dictionary<string, string[]> Last = new Dictionary<string, string[]>
        {
            { "england", new string[] { "Smith", "Johnson", "Williams", "Brown", "Taylor", "Davies", "Wilson", "Evans", "Roberts", "Walker", "Wright", "Robinson", "Thompson", "White", "Hughes", "Clarke", "Hall", "Green", "Baker", "Cooper" } },
            { "spain", new string[] { "García", "Martínez", "López", "Sánchez", "Pérez", "Gómez", "Fernández", "Ruiz", "Díaz", "Moreno", "Álvarez", "Romero", "Navarro", "Torres", "Domínguez", "Vázquez", "Ramos", "Gil", "Serrano", "Molina" } },
            { "italy", new string[] { "Rossi", "Russo", "Ferrari", "Esposito", "Bianchi", "Romano", "Colombo", "Ricci", "Marino", "Greco", "Bruno", "Gallo", "Conti", "De Luca", "Costa", "Giordano", "Mancini", "Rizzo", "Lombardi", "Moretti" } },
            { "germany", new string[] { "Müller", "Schmidt", "Schneider", "Fischer", "Weber", "Meyer", "Wagner", "Becker", "Schulz", "Hoffmann", "Koch", "Richter", "Klein", "Wolf", "Neumann", "Schwarz", "Zimmermann", "Braun", "Krüger", "Hartmann" } },
            { "france", new string[] { "Martin", "Bernard", "Dubois", "Thomas", "Robert", "Richard", "Petit", "Durand", "Leroy", "Moreau", "Simon", "Laurent", "Lefebvre", "Michel", "Garcia", "David", "Bertrand", "Roux", "Vincent", "Fournier" } },
            { "brazil", new string[] { "Silva", "Santos", "Oliveira", "Souza", "Lima", "Pereira", "Costa", "Almeida", "Nascimento", "Rocha", "Carvalho", "Araújo", "Ribeiro", "Martins", "Gomes", "Barbosa" } },
            { "argentina", new string[] { "González", "Rodríguez", "Fernández", "López", "Martínez", "Pérez", "Gómez", "Díaz", "Sosa", "Romero", "Álvarez", "Torres", "Benítez", "Acosta", "Medina", "Herrera" } },
            { "africa", new string[] { "Mensah", "Okafor", "Diallo", "Traoré", "Touré", "Owusu", "Adeyemi", "Nwosu", "Kamara", "Boateng", "Diop", "Eze", "Mensah", "Sarr", "Bakayoko", "Osei" } },
            { "asia", new string[] { "Tanaka", "Sato", "Suzuki", "Kim", "Lee", "Park", "Choi", "Yamamoto", "Nakamura", "Kobayashi", "Watanabe", "Jeong", "Kang", "Yoon", "Fujita", "Ito" } },
            { "portugal", new string[] { "Silva", "Costa", "Ferreira", "Pereira", "Oliveira", "Santos", "Rodrigues", "Martins", "Sousa", "Fernandes", "Gonçalves", "Gomes", "Lopes", "Marques", "Almeida", "Ribeiro" } },
            { "netherlands", new string[] { "de Vries", "van Dijk", "Bakker", "Visser", "Smit", "Meijer", "de Boer", "Mulder", "de Groot", "Bos", "Vos", "Peters", "Hendriks", "van Leeuwen", "Dekker", "Brouwer" } }
        };

        private static readonly string[] GlobalRegions = { "brazil", "argentina", "africa", "asia", "portugal", "netherlands", "france", "spain" };

        public static string RegionForLeague(string leagueId)
        {
            switch (leagueId)
            {
                case "pl": return "england";
                case "laliga": return "spain";
                case "seriea": return "italy";
                case "bundesliga": return "germany";
                case "ligue1": return "france";
                default: return "england";
            }
        }

        public static string FirstName(string region, Rng rng)
        {
            string[] pool;
            if (!First.TryGetValue(region, out pool)) pool = First["england"];
            return pool[rng.Next(pool.Length)];
        }

        public static string LastName(string region, Rng rng)
        {
            string[] pool;
            if (!Last.TryGetValue(region, out pool)) pool = Last["england"];
            return pool[rng.Next(pool.Length)];
        }

        public static string YouthName(string leagueId, Rng rng)
        {
            string local = RegionForLeague(leagueId);
            string region = rng.NextDouble() < 0.62 ? local : GlobalRegions[rng.Next(GlobalRegions.Length)];
            return FirstName(region, rng) + " " + LastName(region, rng);
        }

        public static string ProspectName(string region, Rng rng)
        {
            if (string.IsNullOrEmpty(region)) region = GlobalRegions[rng.Next(GlobalRegions.Length)];
            return FirstName(region, rng) + " " + LastName(region, rng);
        }

        public static string ScoutName(Rng rng)
        {
            string region = GlobalRegions[rng.Next(GlobalRegions.Length)];
            return FirstName(region, rng) + " " + LastName(region, rng);
        }

        public static string RegionLabel(string region)
        {
            switch (region)
            {
                case "england": return "英伦";
                case "spain": return "伊比利亚";
                case "italy": return "意大利";
                case "germany": return "中欧";
                case "france": return "法国";
                case "brazil": return "巴西";
                case "argentina": return "阿根廷";
                case "africa": return "非洲";
                case "asia": return "亚洲";
                case "portugal": return "葡萄牙";
                case "netherlands": return "低地国家";
                default: return region;
            }
        }
    }
}
