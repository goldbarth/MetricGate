module Sprites
  # Pixel grids of the UI state sprites (#261, plan "UI concept" > "UI states as sprites" and "Assets").
  #
  # Every sprite is original work drawn here as text; no asset, character or palette of an existing game.
  # Each character is one pixel and names a palette color of app/assets/tailwind/theme.css (#259);
  # "." is transparent. Frames are 16x16 or 32x32 and are exported side by side as one sprite sheet.
  # After editing a grid, run `bin/rails sprites:generate` and commit the PNG and .piskel files.
  module Catalog
    LEGEND = {
      "." => nil,
      "K" => "void",
      "N" => "night",
      "S" => "shale",
      "I" => "iron",
      "F" => "fog",
      "B" => "bone",
      "C" => "chalk",
      "M" => "moss",
      "P" => "pine",
      "E" => "ember",
      "R" => "rust",
      "H" => "honey",
      "O" => "ochre",
      "Y" => "sky",
      "L" => "lapis"
    }.freeze

    # fps is the frame rate the .piskel preview plays at; the CSS in app/assets/tailwind/sprites.css sets
    # the animation in the app.
    Sprite = Data.define(:name, :state, :description, :fps, :frames) do
      def size = frames.first.size
      def frame_count = frames.size
    end

    # The guardian, facing right: head and plume, torso with swinging arm, legs per run frame.
    GUARDIAN_HEAD = [
      "......KKK.......",
      ".....KRRRK......",
      "....KKKKKKK.....",
      "...KFFFFFFFK....",
      "..KFCCFFFFFFK...",
      "..KFCFFKKKKKK...",
      "..KFFFKYYKYYK...",
      "..KIFFFKKKKKK...",
      "...KIIIIIIIK...."
    ].freeze

    GUARDIAN_TORSO_ARM_FORWARD = [
      "...KKLLLLLKK....",
      "..KLLLYLLLLBK...",
      "..KLLLLLLLKK....",
      "...KOOHOOOK....."
    ].freeze

    GUARDIAN_TORSO_ARM_DOWN = [
      "...KKLLLLLKK....",
      "..KLLLYLLLLK....",
      "..KLLLLLLBLK....",
      "...KOOHOOOK....."
    ].freeze

    GUARDIAN_TORSO_ARM_BACK = [
      "...KKLLLLLKK....",
      ".KBLLLYLLLLK....",
      "..KKLLLLLLLK....",
      "...KOOHOOOK....."
    ].freeze

    LOADING = Sprite.new(
      name: "loading",
      state: :loading,
      description: "Loading: the guardian runs (4-frame run cycle).",
      fps: 8,
      frames: [
        GUARDIAN_HEAD + GUARDIAN_TORSO_ARM_BACK + [
          "...KSSK..KIIK...",
          "..KSSK....KIIK..",
          "..KKK.....KKKK.."
        ],
        GUARDIAN_HEAD + GUARDIAN_TORSO_ARM_DOWN + [
          "....KSSKIIK.....",
          "....KSSKKIIK....",
          "....KKKK.KKKK..."
        ],
        GUARDIAN_HEAD + GUARDIAN_TORSO_ARM_FORWARD + [
          "...KIIK..KSSK...",
          "..KIIK....KSSK..",
          "..KKK.....KKKK.."
        ],
        GUARDIAN_HEAD + GUARDIAN_TORSO_ARM_DOWN + [
          "....KIIKSSK.....",
          "....KIIKKSSK....",
          "....KKKK.KKKK..."
        ]
      ]
    )

    # The guardian lies on its back, visor dark; a "z" rises and grows.
    EMPTY = Sprite.new(
      name: "empty",
      state: :empty,
      description: "Empty: the guardian sleeps (2 frames).",
      fps: 2,
      frames: [
        [
          "................",
          "................",
          "................",
          "................",
          "................",
          "..........KKKK..",
          "..........KYYK..",
          "..........KKYK..",
          "..........KYKK..",
          "...KKK....KYYK..",
          "..KFFFKK..KKKK..",
          ".KFCFFFFKKKKKKK.",
          ".KFFKKKFKLLLLOK.",
          ".KFFKNNFKLLYLOSK",
          ".KIFFFFIKLLLLOSK",
          "..KKKKKKKKKKKKK."
        ],
        [
          "........KKKKKK..",
          "........KYYYYK..",
          "........KKKYKK..",
          "........KKYKK...",
          "........KYKKKK..",
          "........KYYYYK..",
          "........KKKKKK..",
          "................",
          "................",
          "...KKK..........",
          "..KFFFKK........",
          ".KFCFFFFKKKKKKK.",
          ".KFFKKKFKLLLLOK.",
          ".KFFKNNFKLLYLOSK",
          ".KIFFFFIKLLLLOSK",
          "..KKKKKKKKKKKKK."
        ]
      ]
    )

    # Two gate leaves swing open; sparks flash and settle. The last frame is the resting state.
    SUCCESS = Sprite.new(
      name: "success",
      state: :success,
      description: "Success: the gate opens with a short spark (4 frames, ends open).",
      fps: 12,
      frames: [
        [
          "................",
          "................",
          ".KKKKKKKKKKKKKK.",
          ".KIFFFFFFFFFFIK.",
          ".KIKKKKKKKKKKIK.",
          ".KIKOOOKKOOOKIK.",
          ".KIKOHOKKOHOKIK.",
          ".KIKOOOKKOOOKIK.",
          ".KIKOOOKKOOOKIK.",
          ".KIKOOHKKHOOKIK.",
          ".KIKOOOKKOOOKIK.",
          ".KIKOHOKKOHOKIK.",
          ".KIKOOOKKOOOKIK.",
          ".KIKOOOKKOOOKIK.",
          ".KIKKKKKKKKKKIK.",
          ".KKK........KKK."
        ],
        [
          "................",
          "................",
          ".KKKKKKKKKKKKKK.",
          ".KIFFFFFFFFFFIK.",
          ".KIKKKKKKKKKKIK.",
          ".KIKOOK..KOOKIK.",
          ".KIKOHK..KHOKIK.",
          ".KIKOOK..KOOKIK.",
          ".KIKOOKMMKOOKIK.",
          ".KIKOHKMMKHOKIK.",
          ".KIKOOKMMKOOKIK.",
          ".KIKOHKMMKHOKIK.",
          ".KIKOOKMMKOOKIK.",
          ".KIKOOKMMKOOKIK.",
          ".KIKKKKMMKKKKIK.",
          ".KKK...MM...KKK."
        ],
        [
          "H......C......H.",
          ".H.....H.....H..",
          ".KKKKKKKKKKKKKK.",
          ".KIFFFFFFFFFFIK.",
          ".KIKK......KKIK.",
          ".KIKK..HH..KKIK.",
          ".KIKK.HCCH.KKIK.",
          "CKIKK.HCCH.KKIKC",
          ".KIKK..HH..KKIK.",
          ".KIKKMMMMMMKKIK.",
          ".KIKKMMMMMMKKIK.",
          ".KIKKMMMMMMKKIK.",
          ".KIKKMMMMMMKKIK.",
          ".KIKKMMMMMMKKIK.",
          ".KIKKMMMMMMKKIK.",
          ".KKK.MMMMMM.KKK."
        ],
        [
          "...............H",
          "H...............",
          ".KKKKKKKKKKKKKK.",
          ".KIFFFFFFFFFFIK.",
          ".KIKK......KKIK.",
          ".KIKK...H..KKIK.",
          ".KIKK..HCH.KKIK.",
          ".KIKK...H..KKIK.",
          ".KIKK......KKIK.",
          ".KIKKMMMMMMKKIK.",
          ".KIKKMMMMMMKKIK.",
          ".KIKKMMMMMMKKIK.",
          ".KIKKMMMMMMKKIK.",
          ".KIKKMMMMMMKKIK.",
          ".KIKKMMMMMMKKIK.",
          ".KKK.MMMMMM.KKK."
        ]
      ]
    )

    # A speech bubble with "!" over an input field whose border blinks red. Frame 0 (red) is the resting state.
    VALIDATION_ERROR = Sprite.new(
      name: "validation_error",
      state: :validation_error,
      description: "Validation error: the field blinks red under a hint speech bubble (2 frames).",
      fps: 6,
      frames: [
        [
          "....KKKKKKKK....",
          "...KCCCCCCCCK...",
          "...KCCCRRCCCK...",
          "...KCCCRRCCCK...",
          "...KCCCRRCCCK...",
          "...KCCCCCCCCK...",
          "...KCCCRRCCCK...",
          "....KKKCCKKK....",
          "......KCK.......",
          ".......K........",
          "KKKKKKKKKKKKKKKK",
          "KEEEEEEEEEEEEEEK",
          "KECCCCCCCCCCCCEK",
          "KECSSSSSSCCCCCEK",
          "KEEEEEEEEEEEEEEK",
          "KKKKKKKKKKKKKKKK"
        ],
        [
          "....KKKKKKKK....",
          "...KCCCCCCCCK...",
          "...KCCCRRCCCK...",
          "...KCCCRRCCCK...",
          "...KCCCRRCCCK...",
          "...KCCCCCCCCK...",
          "...KCCCRRCCCK...",
          "....KKKCCKKK....",
          "......KCK.......",
          ".......K........",
          "KKKKKKKKKKKKKKKK",
          "KIIIIIIIIIIIIIIK",
          "KICCCCCCCCCCCCIK",
          "KICSSSSSSCCCCCIK",
          "KIIIIIIIIIIIIIIK",
          "KKKKKKKKKKKKKKKK"
        ]
      ]
    )

    UNAUTHENTICATED = Sprite.new(
      name: "unauthenticated",
      state: :unauthenticated,
      description: "401: a key.",
      fps: 1,
      frames: [
        [
          "................",
          "................",
          "................",
          "..KKKK..........",
          ".KHHHHK.........",
          "KHCHHHOK........",
          "KHHKKHOKKKKKKKK.",
          "KHHKKHOHHHHHHHOK",
          "KHHHHHOOOOOOOOOK",
          ".KHOOOK.KOOKKOK.",
          "..KKKK..KOOKKOK.",
          ".........KK..K..",
          "................",
          "................",
          "................",
          "................"
        ]
      ]
    )

    FORBIDDEN = Sprite.new(
      name: "forbidden",
      state: :forbidden,
      description: "403: a locked door.",
      fps: 1,
      frames: [
        [
          "....KKKKKKKK....",
          "...KSSSSSSSSK...",
          "..KSOOOOOOOOSK..",
          "..KSOHOOOHOOSK..",
          "..KSOOOOOOOOSK..",
          "..KSIIIIIIIISK..",
          "..KSOOOKKOOOSK..",
          "..KSOOKIIKOOSK..",
          "..KSOOKOOKOOSK..",
          "..KSOKHHHHKOSK..",
          "..KSIKHKKHKISK..",
          "..KSOKHOOHKOSK..",
          "..KSOKKKKKKOSK..",
          "..KSIIIIIIIISK..",
          "..KSOOOOOOOOSK..",
          "..KKKKKKKKKKKK.."
        ]
      ]
    )

    # An unrolled map with nothing on it but a trail that ends at a question mark.
    NOT_FOUND = Sprite.new(
      name: "not_found",
      state: :not_found,
      description: "404: an empty map.",
      fps: 1,
      frames: [
        [
          "................",
          "................",
          ".KKKKKKKKKKKKKK.",
          "KOHOKBBBBBBKOHOK",
          "KOHOKBBBBBBKOHOK",
          "KOHOKBFBBBBKOHOK",
          "KOHOKBBBBSSKOHOK",
          "KOHOKBFBBBSKOHOK",
          "KOHOKBBBBSBKOHOK",
          "KOHOKBFBBBBKOHOK",
          "KOHOKBBBBSBKOHOK",
          "KOHOKBFBBBBKOHOK",
          "KOHOKBBBBBBKOHOK",
          "KOOOKKKKKKKKOOOK",
          ".KKK........KKK.",
          "................"
        ]
      ]
    )

    # A narrow gate with a guardian on either side, both trying to pass at once.
    CONFLICT = Sprite.new(
      name: "conflict",
      state: :conflict,
      description: "409: two figures at the same gate.",
      fps: 1,
      frames: [
        [
          "................................",
          "................................",
          "................................",
          "................................",
          "................................",
          "...........KKKKKKKKKK...........",
          "..........KIFFFFFFFFIK..........",
          "..........KIKKKKKKKKIK..........",
          "..........KIK......KIK..........",
          "..........KIK..HH..KIK..........",
          "..........KIK.HKKH.KIK..........",
          "..........KIK...KH.KIK..........",
          "..........KIK..KH..KIK..........",
          "...KKK....KIK......KIK....KKK...",
          "..KRRRK...KIK..KH..KIK...KRRRK..",
          ".KKKKKKK..KIK......KIK..KKKKKKK.",
          ".KFFFFFFK.KIK......KIK.KFFFFFFK.",
          ".KFCKKKKK.KIK......KIK.KKKKKCFK.",
          ".KFKYKYKK.KIK......KIK.KKYKYKFK.",
          ".KIFKKKKK.KIK......KIK.KKKKKFIK.",
          "..KIIIIK..KIK......KIK..KIIIIK..",
          "..KLLLLKK.KIK......KIK.KKPPPPK..",
          ".KLLYLLLBKKIK......KIKKBPPPYPPK.",
          ".KLLLLLLK.KIK......KIK.KPPPPPPK.",
          "..KOHOOK..KIK......KIK..KOOHOK..",
          "..KSSKSSK.KIK......KIK.KSSKSSK..",
          "..KSSKSSK.KIK......KIK.KSSKSSK..",
          "..KKK.KKK.KIK......KIK.KKK.KKK..",
          "KKKKKKKKKKKIKKKKKKKKIKKKKKKKKKKK",
          "SSSSSSSSSSSSSSSSSSSSSSSSSSSSSSSS",
          "KKKKKKKKKKKKKKKKKKKKKKKKKKKKKKKK",
          "................................"
        ]
      ]
    )

    # A cable cut in two, the frayed copper ends sparking in turn.
    UNAVAILABLE = Sprite.new(
      name: "unavailable",
      state: :unavailable,
      description: "Backend unreachable: a cut cable with sparking ends (2 frames).",
      fps: 4,
      frames: [
        [
          "................",
          "................",
          "................",
          "................",
          "......H.........",
          ".....HCH........",
          "KKKKK.HK.KKKKKKK",
          "SSSSSK.HKOSSSSSS",
          "IIIIIKH.KHIIIIII",
          "SSSSSKOHKOSSSSSS",
          "KKKKK.K.H.KKKKKK",
          "................",
          "................",
          "................",
          "................",
          "................"
        ],
        [
          "................",
          "................",
          "................",
          "................",
          "................",
          "................",
          "KKKKK.KK.KKKKKKK",
          "SSSSSKOHKOSSSSSS",
          "IIIIIKH.KHIIIIII",
          "SSSSSKOHKOSSSSSS",
          "KKKKK.KH..KKKKKK",
          ".........HCH....",
          "..........H.....",
          "................",
          "................",
          "................"
        ]
      ]
    )

    ALL = [ LOADING, EMPTY, SUCCESS, VALIDATION_ERROR, UNAUTHENTICATED, FORBIDDEN, NOT_FOUND, CONFLICT, UNAVAILABLE ].freeze
  end
end
