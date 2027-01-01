<?php
// Moodle's question generator loads files whose classes extend PHPUnit's. A Moodle site has no PHPUnit, and the lab runs
// no test, so empty classes are enough.

namespace PHPUnit\Framework {
    abstract class Assert {
    }

    abstract class TestCase extends Assert {
    }
}

namespace PHPUnit\Framework\Constraint {
    abstract class Constraint {
    }
}
