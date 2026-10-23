from test.bases import WorldTestBase

from .. import items, opening
from . import recorder

# What pre_fill placed is recorded from outside the World, so the World carries
# nothing that only tests read. See recorder.py.
recorder.install()


class CW4TestBase(WorldTestBase):
    game = "Creeper World 4"

    # Our own progression fill (opening.place_own_progression) is OFF for these
    # tests by default. Access tests are about the RULES, and a pre-placed item
    # defeats them: collect_all_but's sweep picks an excluded item back up from
    # the location it was placed in, and assertAccessDependency looks for its
    # items only in the pool. The fill itself is covered by test_fill (see
    # FILL_TESTS), TestOwnProgressionFill and TestEarlyPlacementIsUndoneOnRetry.
    #
    # Set `own_fill = True` on a subclass to test with it enabled.
    own_fill = False

    # ...EXCEPT the inherited tests about GENERATING rather than the rules. They
    # must run the path a real seed takes, own fill included: generating without
    # it is a configuration that never ships. See
    # docs/design/2026-09-14-fill-reliability.md "The test path is not the
    # shipped path".
    #
    # Keyed on the test NAME rather than a class flag because it varies per
    # test, not per class: TestAllWeightsZero needs an untouched pool for its
    # own assertions and the shipped fill for the inherited test_fill.
    FILL_TESTS = frozenset({"test_fill"})

    @property
    def prefill(self) -> recorder.PreFillRecord:
        """What this test's World.pre_fill placed."""
        return recorder.of(self.world)

    def setUp(self) -> None:
        self._own_fill_attempts = opening.OWN_FILL_ATTEMPTS
        if not (self.own_fill or self._testMethodName in self.FILL_TESTS):
            opening.OWN_FILL_ATTEMPTS = 0
        try:
            super().setUp()
        finally:
            opening.OWN_FILL_ATTEMPTS = self._own_fill_attempts
