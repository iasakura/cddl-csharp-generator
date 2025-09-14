using System;

namespace SampleNet461App
{
    internal static class Program
    {
        private static void Main()
        {
            // NOTE: Person class is generated from schemas/person.cddl at build time
            var p = new Person
            {
                Name = "Alice",
                Age = 30,
                Nickname = "alice",
            };

            var bytes = p.ToCbor();
            Console.WriteLine($"CBOR bytes: {bytes.Length}");

            var p2 = Person.FromCbor(bytes);
            Console.WriteLine($"Name={p2.Name}, Age={p2.Age}, Nickname={(p2.Nickname ?? "<null>")}");
        }
    }
}

