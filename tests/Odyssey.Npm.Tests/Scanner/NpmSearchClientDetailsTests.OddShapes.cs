using Odyssey.Abstractions.Security.CredentialTrust;
using Odyssey.Npm.Scanner.Tests.Fakes;

namespace Odyssey.Npm.Scanner.Tests;

public sealed partial class NpmSearchClientDetailsTests
{
    [Test]
    [Arguments("[\"node >= 0.3.6\"]", null)]
    [Arguments("{\"node\":\">=16\",\"npm\":5}", ">=16")]
    public async Task GetPackageDetailsAsync_EnginesNotAMapOfStrings_KeepsOnlyTheStringRanges(
        string engines, string? expectedNode)
    {
        var json = "{\"name\":\"lodash\",\"dist-tags\":{\"latest\":\"1.0.0\"},"
            + "\"versions\":{\"1.0.0\":{\"version\":\"1.0.0\",\"engines\":" + engines + "}}}";
        var client = CreateClient(new FakeNpmHttpHandler().AddResponse("lodash", json));

        var result = await client.GetPackageDetailsAsync(
            "lodash", "https://registry.npmjs.org", AuthCredential.None, CancellationToken.None);

        await Assert.That(result!.Engines?.GetValueOrDefault("node")).IsEqualTo(expectedNode);
        await Assert.That(result.Engines?.ContainsKey("npm") ?? false).IsFalse();
    }

    [Test]
    public async Task GetPackageDetailsAsync_LicenseObjectAtTopAndVersion_ReadsItsType()
    {
        var json = "{\"name\":\"lodash\",\"license\":{\"type\":\"BSD\"},\"dist-tags\":{\"latest\":\"1.0.0\"},"
            + "\"versions\":{\"1.0.0\":{\"version\":\"1.0.0\",\"license\":{\"type\":\"MIT\"}}}}";
        var client = CreateClient(new FakeNpmHttpHandler().AddResponse("lodash", json));

        var result = await client.GetPackageDetailsAsync(
            "lodash", "https://registry.npmjs.org", AuthCredential.None, CancellationToken.None);

        await Assert.That(result!.License).IsEqualTo("MIT");
    }

    [Test]
    public async Task GetPackageDetailsAsync_RepositoryAsABareString_ReadsItAsTheUrl()
    {
        var json = "{\"name\":\"lodash\",\"repository\":\"git+https://github.com/lodash/lodash.git\","
            + "\"dist-tags\":{\"latest\":\"1.0.0\"},\"versions\":{\"1.0.0\":{\"version\":\"1.0.0\"}}}";
        var client = CreateClient(new FakeNpmHttpHandler().AddResponse("lodash", json));

        var result = await client.GetPackageDetailsAsync(
            "lodash", "https://registry.npmjs.org", AuthCredential.None, CancellationToken.None);

        await Assert.That(result!.RepositoryUrl).IsEqualTo("https://github.com/lodash/lodash");
        await Assert.That(result.RepositoryType).IsNull();
    }

    [Test]
    public async Task GetPackageDetailsAsync_NameDescriptionAndHomepageNotStrings_ReadAsMissing()
    {
        var json = "{\"name\":5,\"description\":[\"Utilities\"],\"homepage\":[\"https://lodash.com\"],"
            + "\"dist-tags\":{\"latest\":\"1.0.0\"},\"versions\":{\"1.0.0\":{\"version\":\"1.0.0\"}}}";
        var client = CreateClient(new FakeNpmHttpHandler().AddResponse("lodash", json));

        var result = await client.GetPackageDetailsAsync(
            "lodash", "https://registry.npmjs.org", AuthCredential.None, CancellationToken.None);

        await Assert.That(result!.PackageId).IsEqualTo("lodash");
        await Assert.That(result.Description).IsNull();
        await Assert.That(result.HomepageUrl).IsNull();
        await Assert.That(result.Version).IsEqualTo("1.0.0");
    }

    [Test]
    [Arguments("\"repository\":[\"git://github.com/x/y.git\"]")]
    [Arguments("\"repository\":{\"url\":1}")]
    [Arguments("\"repository\":null")]
    [Arguments("\"keywords\":5")]
    [Arguments("\"keywords\":null")]
    [Arguments("\"maintainers\":\"Jane <jane@example.com>\"")]
    [Arguments("\"maintainers\":{\"name\":\"Jane\"}")]
    [Arguments("\"maintainers\":null")]
    [Arguments("\"homepage\":{\"url\":\"https://lodash.com\"}")]
    [Arguments("\"time\":{\"unpublished\":{\"time\":\"2022-01-01T00:00:00.000Z\",\"versions\":[\"0.9.0\"]}}")]
    [Arguments("\"time\":null")]
    public async Task GetPackageDetailsAsync_TopLevelFieldInAnOddShape_ReadsTheRestOfThePackument(string field)
    {
        var json = "{\"name\":\"lodash\",\"description\":\"Utilities\"," + field + ","
            + "\"dist-tags\":{\"latest\":\"1.0.0\"},\"versions\":{\"1.0.0\":{\"version\":\"1.0.0\"}}}";
        var client = CreateClient(new FakeNpmHttpHandler().AddResponse("lodash", json));

        var result = await client.GetPackageDetailsAsync(
            "lodash", "https://registry.npmjs.org", AuthCredential.None, CancellationToken.None);

        await Assert.That(result!.Description).IsEqualTo("Utilities");
        await Assert.That(result.Version).IsEqualTo("1.0.0");
        await Assert.That(result.RepositoryUrl).IsNull();
        await Assert.That(result.RepositoryType).IsNull();
        await Assert.That(result.Keywords).IsEmpty();
        await Assert.That(result.Author).IsNull();
        await Assert.That(result.HomepageUrl).IsNull();
    }

    [Test]
    public async Task GetPackageDetailsAsync_KeywordsAndMaintainersWithOddEntries_KeepTheReadableOnes()
    {
        var json = "{\"name\":\"lodash\",\"keywords\":[\"util\",1,null,\"\"],"
            + "\"maintainers\":[42,{\"email\":\"jane@example.com\"},{\"name\":\"jdalton\",\"email\":5}],"
            + "\"dist-tags\":{\"latest\":\"1.0.0\",\"beta\":1},\"versions\":{\"1.0.0\":{\"version\":\"1.0.0\"}}}";
        var client = CreateClient(new FakeNpmHttpHandler().AddResponse("lodash", json));

        var result = await client.GetPackageDetailsAsync(
            "lodash", "https://registry.npmjs.org", AuthCredential.None, CancellationToken.None);

        await Assert.That(result!.Keywords).IsEquivalentTo(["util"]);
        await Assert.That(result.Author).IsEqualTo("jdalton");
        await Assert.That(result.Version).IsEqualTo("1.0.0");
    }

    [Test]
    [Arguments("Jane Doe <jane@example.com> (https://jane.dev)")]
    [Arguments("Jane Doe (https://jane.dev) <jane@example.com>")]
    [Arguments("  Jane Doe  ")]
    public async Task GetPackageDetailsAsync_MaintainerAsAPersonString_ReadsTheName(string person)
    {
        var json = "{\"name\":\"lodash\",\"maintainers\":[\"" + person + "\"],"
            + "\"dist-tags\":{\"latest\":\"1.0.0\"},\"versions\":{\"1.0.0\":{\"version\":\"1.0.0\"}}}";
        var client = CreateClient(new FakeNpmHttpHandler().AddResponse("lodash", json));

        var result = await client.GetPackageDetailsAsync(
            "lodash", "https://registry.npmjs.org", AuthCredential.None, CancellationToken.None);

        await Assert.That(result!.Author).IsEqualTo("Jane Doe");
    }

    [Test]
    public async Task GetPackageDetailsAsync_PersonStringWithNoName_GivesTheNextMaintainer()
    {
        var json = "{\"name\":\"lodash\",\"maintainers\":[\"<jane@example.com>\",\"jdalton\"],"
            + "\"dist-tags\":{\"latest\":\"1.0.0\"},\"versions\":{\"1.0.0\":{\"version\":\"1.0.0\"}}}";
        var client = CreateClient(new FakeNpmHttpHandler().AddResponse("lodash", json));

        var result = await client.GetPackageDetailsAsync(
            "lodash", "https://registry.npmjs.org", AuthCredential.None, CancellationToken.None);

        await Assert.That(result!.Author).IsEqualTo("jdalton");
    }

    [Test]
    public async Task GetPackageDetailsAsync_KeywordsAsALoneString_SplitsItAsNpmDoes()
    {
        var json = "{\"name\":\"lodash\",\"keywords\":\"cli, build tools,fast\","
            + "\"dist-tags\":{\"latest\":\"1.0.0\"},\"versions\":{\"1.0.0\":{\"version\":\"1.0.0\"}}}";
        var client = CreateClient(new FakeNpmHttpHandler().AddResponse("lodash", json));

        var result = await client.GetPackageDetailsAsync(
            "lodash", "https://registry.npmjs.org", AuthCredential.None, CancellationToken.None);

        await Assert.That(result!.Keywords).IsEquivalentTo(["cli", "build tools,fast"]);
    }

    [Test]
    [Arguments("\"npm/security-holder\"", "https://github.com/npm/security-holder")]
    [Arguments("\"github:lodash/lodash\"", "https://github.com/lodash/lodash")]
    [Arguments("\"gitlab:gitlab-org/gitlab\"", "https://gitlab.com/gitlab-org/gitlab")]
    [Arguments("\"bitbucket:atlassian/python-bitbucket\"", "https://bitbucket.org/atlassian/python-bitbucket")]
    [Arguments("\"gist:11081aaa281\"", "https://gist.github.com/11081aaa281")]
    [Arguments("{\"type\":\"git\",\"url\":\"github:lodash/lodash\"}", "https://github.com/lodash/lodash")]
    public async Task GetPackageDetailsAsync_RepositoryInShorthand_ReadsTheFullUrl(string repository, string expected)
    {
        var json = "{\"name\":\"lodash\",\"repository\":" + repository + ","
            + "\"dist-tags\":{\"latest\":\"1.0.0\"},\"versions\":{\"1.0.0\":{\"version\":\"1.0.0\"}}}";
        var client = CreateClient(new FakeNpmHttpHandler().AddResponse("lodash", json));

        var result = await client.GetPackageDetailsAsync(
            "lodash", "https://registry.npmjs.org", AuthCredential.None, CancellationToken.None);

        await Assert.That(result!.RepositoryUrl).IsEqualTo(expected);
    }

    [Test]
    public async Task GetPackageDetailsAsync_UnreadableLatestVersion_FallsBackToThePackument()
    {
        var json = "{\"name\":\"lodash\",\"license\":\"MIT\",\"dist-tags\":{\"latest\":\"1.0.0\"},"
            + "\"versions\":{\"1.0.0\":{\"version\":\"1.0.0\",\"license\":\"ISC\",\"types\":[\"index.d.ts\"]}}}";
        var client = CreateClient(new FakeNpmHttpHandler().AddResponse("lodash", json));

        var result = await client.GetPackageDetailsAsync(
            "lodash", "https://registry.npmjs.org", AuthCredential.None, CancellationToken.None);

        await Assert.That(result!.License).IsEqualTo("MIT");
        await Assert.That(result.Engines).IsNull();
    }
}
