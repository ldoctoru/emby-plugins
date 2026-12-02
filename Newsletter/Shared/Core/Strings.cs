using System;
using System.Globalization;

namespace MediaNewsletter.Core
{
    /// <summary>The newsletter's fixed texts in English and Romanian.</summary>
    public sealed class Strings
    {
        public Language Language { get; }
        public Strings(Language language) { Language = language; }

        bool Ro => Language == Language.Romana;

        static readonly string[] MonthsEn = { "January", "February", "March", "April", "May", "June", "July", "August", "September", "October", "November", "December" };
        static readonly string[] MonthsRo = { "ianuarie", "februarie", "martie", "aprilie", "mai", "iunie", "iulie", "august", "septembrie", "octombrie", "noiembrie", "decembrie" };

        public string DefaultSubject => Ro ? "Noutăți pe {server}" : "New on {server}";
        public string DefaultTitle => Ro ? "Ce e nou pe {server}" : "What's new on {server}";
        public string DefaultIntro => Ro ? "Filmele și serialele adăugate între {from} și {to}." : "Films and series added from {from} to {to}.";
        public string Movies => Ro ? "Filme" : "Films";
        public string Series => Ro ? "Seriale" : "Series";
        public string Watch => Ro ? "Vezi pe" : "Watch on";
        public string NewSeries => Ro ? "Serial nou" : "New series";
        public string FooterWhy => Ro ? "Primești acest e-mail pentru că ai acces la {server}." : "You get this email because you have access to {server}.";
        public string TestSubject => Ro ? "Test newsletter {server}" : "{server} newsletter test";
        public string TestBody => Ro ? "Setările de e-mail funcționează. Așa arată următorul număr:" : "The email settings work. This is what the next issue looks like:";
        public string NothingNew => Ro ? "Nimic nou în această perioadă." : "Nothing new in this period.";

        public string More(int n) => Ro ? $"…și încă {n}" : $"…and {n} more";

        public string Season(int n) => (Ro ? "Sezonul " : "Season ") + n;

        public string EpisodesCount(int n) =>
            Ro ? (n == 1 ? "1 episod nou" : n + (n % 100 >= 20 || n % 100 == 0 ? " de episoade noi" : " episoade noi"))
               : (n == 1 ? "1 new episode" : n + " new episodes");

        public string SeasonsCount(int n) =>
            Ro ? (n == 1 ? "1 sezon" : n + (n % 100 >= 20 || n % 100 == 0 ? " de sezoane" : " sezoane")) : (n == 1 ? "1 season" : n + " seasons");

        public string Runtime(int minutes)
        {
            if (minutes < 60) return minutes + " min";
            return (minutes / 60) + (Ro ? " h " : "h ") + (minutes % 60).ToString("00", CultureInfo.InvariantCulture) + (Ro ? " min" : "m");
        }

        // month names written out, so it doesn't depend on the server's installed cultures
        public string Date(DateTimeOffset d) =>
            Ro ? d.Day + " " + MonthsRo[d.Month - 1] + " " + d.Year : MonthsEn[d.Month - 1] + " " + d.Day + ", " + d.Year;

        public string Fill(string template, string server, DateTimeOffset from, DateTimeOffset to) =>
            (template ?? "").Replace("{server}", server ?? "").Replace("{from}", Date(from)).Replace("{to}", Date(to));
    }
}
